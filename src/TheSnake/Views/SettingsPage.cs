using Microsoft.Maui.Controls.Shapes;
using SkiaSharp;
using TheSnake.Controls;
using TheSnake.Core;
using TheSnake.Rendering;
using TheSnake.Services;
using TheSnake.Ui;

namespace TheSnake.Views;

/// <summary>Looks, steering, sound, ads and privacy.</summary>
public sealed class SettingsPage : ToyPage
{
    private static readonly int[] BreakMinutes = [0, 30, 60];

    private readonly AppSettings _settings = ServiceHelper.Get<AppSettings>();
    private readonly IStoreService _shop = ServiceHelper.Get<IStoreService>();
    private readonly IAdService _ads = ServiceHelper.Get<IAdService>();
    private readonly ProgressStore _store = ServiceHelper.Get<ProgressStore>();
    private readonly List<(Border Tile, Func<bool> IsChosen, ArtView Art)> _tiles = [];
    private readonly View _removeAds;
    private readonly View _privacy;

    public SettingsPage()
    {
        var body = new VerticalStackLayout { Spacing = 12 };
        void Section(string title, params View[] views)
        {
            var heading = Kit.Heading(title);
            heading.Margin = new Thickness(0, 14, 0, 0);
            body.Children.Add(heading);
            foreach (var view in views)
            {
                body.Children.Add(view);
            }
        }

        var back = Kit.Icon("Back", Icons.Back, () => _ = Navigation.PopAsync(animated: false));
        var title = Kit.Title("Settings");
        title.VerticalOptions = LayoutOptions.Center;
        var top = new Grid { ColumnDefinitions = { new ColumnDefinition(GridLength.Auto), new ColumnDefinition(GridLength.Star) }, ColumnSpacing = 14 };
        top.Add(back);
        top.Add(title, 1);
        body.Children.Add(top);

        Section("Look", Gallery([.. Look.All.Select(LookTile)]));
        Section("Snake paint", Gallery([.. Look.Paints.Select((_, i) => PaintTile(i))]));
        Section("Steering",
            new Segments(["Round pad", "Swipe"], _settings.Controls == ControlScheme.Swipe ? 1 : 0, i => _settings.Controls = i == 1 ? ControlScheme.Swipe : ControlScheme.DPad),
            new Segments(["Left thumb", "Right thumb"], _settings.LeftHand ? 0 : 1, i => _settings.LeftHand = i == 0),
            Kit.Body("You can always swipe on the board as well. Keyboards and game controllers work too."));
        Section("Sound and feel",
            new Segments(["Sound on", "Sound off"], _settings.Sound ? 0 : 1, i => _settings.Sound = i == 0),
            new Segments(["Vibration on", "Vibration off"], _settings.Vibration ? 0 : 1, i => _settings.Vibration = i == 0),
            new Segments(["Full motion", "Less motion"], _settings.ReduceMotion ? 1 : 0, i => _settings.ReduceMotion = i == 1));
        Section("Race your best run",
            new Segments(["Ghost on", "Ghost off"], _settings.Ghost ? 0 : 1, i => _settings.Ghost = i == 0),
            Kit.Body("A faint snake plays your best run again on the same board, in Daily Run, Weekly Arena and friend codes."));
        Section("Break reminder",
            new Segments(["Off", "30 minutes", "1 hour"], Math.Max(0, Array.IndexOf(BreakMinutes, _settings.BreakReminderMinutes)), i => _settings.BreakReminderMinutes = BreakMinutes[i]));

        _removeAds = Kit.Primary(_shop.RemoveAdsPrice is { } price ? $"Remove ads for {price}" : "Remove ads", async () =>
        {
            await RemoveAdsFlow.RunAsync();
            RefreshShop();
        });
        _privacy = Kit.Secondary("Privacy options", async () => await _ads.ShowPrivacyOptionsAsync());
        Section("Ads and privacy",
            _removeAds,
            Kit.Secondary("Restore purchases", async () =>
            {
                await _shop.RefreshAsync();
                RefreshShop();
                await Dialogs.AlertAsync("Restore purchases", _shop.IsAdFree ? "Remove ads is active on this phone." : "No Remove ads purchase was found for this Google account.");
            }),
            _privacy);
        Section("About", Kit.Body($"The Snake {AppInfo.Current.VersionString}\nCopyright (c) 2026 VISHVPlus. All rights reserved.\nLettering is Fredoka, used under the SIL Open Font License."));

        Layer.Children.Add(new ScrollView { Content = body });
        (body.Padding, body.MaximumWidthRequest) = (new Thickness(20, 12, 20, 32), 600);
        RefreshShop();
    }

    private void RefreshShop()
    {
        _removeAds.IsVisible = !_shop.IsAdFree;
        _privacy.IsVisible = _ads.PrivacyOptionsRequired;
    }

    /// <summary>Three equal tiles per row.</summary>
    private static Grid Gallery(IReadOnlyList<View> tiles)
    {
        var grid = new Grid { ColumnSpacing = 10, RowSpacing = 10, ColumnDefinitions = { new ColumnDefinition(GridLength.Star), new ColumnDefinition(GridLength.Star), new ColumnDefinition(GridLength.Star) } };
        for (int i = 0; i < tiles.Count; i++)
        {
            if (i % 3 == 0)
            {
                grid.RowDefinitions.Add(new RowDefinition(GridLength.Auto));
            }

            grid.Add(tiles[i], i % 3, i / 3);
        }

        return grid;
    }

    private Border LookTile(Look look)
    {
        int needed = Progression.LookUnlocks.First(l => l.Look == look.Name).Stars;
        bool open = Progression.IsLookOpen(_store.Progress, look.Name);
        return Tile(look.Name, open ? look.Name : $"{needed} stars", 84, open, () => _settings.Look == look.Name,
            (c, toys, _, w, h) => Sample(c, toys, look.WithPaint(_settings.Paint), w, h, board: true),
            async () =>
            {
                if (!open)
                {
                    await Dialogs.AlertAsync(look.Name, $"This look opens at {needed} stars. You have {_store.Progress.TotalStars}. Earn stars from levels and daily missions.");
                    return;
                }

                _settings.Look = look.Name;
                ThemeManager.ApplySaved();
                RefreshTiles();
            });
    }

    private Border PaintTile(int index)
    {
        string name = Look.Paints[index].Name;
        return Tile(name, name, 48, true, () => _settings.Paint == index,
            (c, toys, _, w, h) => Sample(c, toys, Look.Get(_settings.Look).WithPaint(index), w, h, board: false),
            () =>
            {
                _settings.Paint = index;
                ThemeManager.ApplySaved();
                RefreshTiles();
                return Task.CompletedTask;
            });
    }

    private Border Tile(string name, string caption, double height, bool open, Func<bool> isChosen, Action<SKCanvas, ToyBox, Look, float, float> draw, Func<Task> onPick)
    {
        var art = new ArtView(draw) { HeightRequest = height, Opacity = open ? 1 : 0.45 };
        var label = Kit.Strong(caption);
        label.FontSize = 16;
        label.HorizontalTextAlignment = TextAlignment.Center;
        label.MaxLines = 1;
        label.LineBreakMode = LineBreakMode.TailTruncation;
        var tile = new Border
        {
            Padding = 5,
            StrokeThickness = 3,
            StrokeShape = new RoundRectangle { CornerRadius = 16 },
            Content = new VerticalStackLayout { Spacing = 4, Children = { new Border { Content = art, StrokeThickness = 0, StrokeShape = new RoundRectangle { CornerRadius = 10 } }, label } },
        };
        tile.SetDynamicResource(BackgroundColorProperty, "Surface");
        SemanticProperties.SetDescription(tile, open ? name : $"{name}, opens later");
        var tap = new TapGestureRecognizer();
        tap.Tapped += async (_, _) =>
        {
            ServiceHelper.Get<Feedback>().Play(Sfx.Click);
            await onPick();
        };
        tile.GestureRecognizers.Add(tap);
        _tiles.Add((tile, isChosen, art));
        tile.SetDynamicResource(Border.StrokeProperty, isChosen() ? "Accent" : "Surface");
        return tile;
    }

    private void RefreshTiles()
    {
        foreach (var (tile, isChosen, art) in _tiles)
        {
            tile.SetDynamicResource(Border.StrokeProperty, isChosen() ? "Accent" : "Surface");
            art.InvalidateSurface();
        }
    }

    /// <summary>A corner of the board with a short snake on it.</summary>
    private static void Sample(SKCanvas c, ToyBox toys, Look look, float w, float h, bool board)
    {
        var a = SKColor.Parse(look.BoardA);
        c.DrawRect(0, 0, w, h, toys.Fill(a));
        const float cell = 17;
        for (int x = 0; board && x * cell < w; x++)
        {
            for (int y = 0; y * cell < h; y++)
            {
                if ((x + y) % 2 == 1)
                {
                    c.DrawRect(x * cell, y * cell, cell, cell, toys.Fill(SKColor.Parse(look.BoardB)));
                }
            }
        }

        var main = SKColor.Parse(look.Paint);
        var accent = SKColor.Parse(look.PaintAccent);
        float y0 = h * (board ? 0.62f : 0.5f), step = 15, x0 = w / 2 - step * 2.4f;
        for (int i = 3; i >= 0; i--)
        {
            TrailArt.Shade(c, toys, look, x0 + (3 - i) * step, y0, 11);
            TrailArt.Bead(c, toys, look, x0 + (3 - i) * step, y0, 0, i == 1 ? accent : main, i == 3 ? 15 : 19, 13);
        }

        TrailArt.Head(c, toys, look, x0 + step * 4.35f, y0, 0, 30, new HeadPose(Mood.Calm, 0.6f, 0.2f));
        if (board && !look.Lcd)
        {
            toys.Fruit(c, 0, w * 0.76f, h * 0.24f, 9);
        }
    }
}
