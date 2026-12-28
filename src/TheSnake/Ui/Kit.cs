using Microsoft.Maui.Controls.Shapes;
using TheSnake.Controls;
using TheSnake.Services;

namespace TheSnake.Ui;

/// <summary>A thick wooden button that sinks when pressed.</summary>
public sealed class ToyButton : Grid
{
    private readonly double _depth;
    private readonly Label? _label;
    private readonly Grid _face;
    private readonly Button _touch;

    public ToyButton(string text, bool main, Action onClick, View? icon = null, double height = 58, double fontSize = 20)
    {
        _depth = height > 52 ? 6 : 4;
        double radius = height > 52 ? 16 : 14;
        HeightRequest = height + _depth;
        _face = new Grid { Margin = new Thickness(0, 0, 0, _depth) };

        var edge = new Border { StrokeThickness = 0, StrokeShape = new RoundRectangle { CornerRadius = radius }, Margin = new Thickness(0, _depth, 0, 0) };
        edge.SetDynamicResource(BackgroundColorProperty, main ? "AccentEdge" : "Stroke");
        var top = new Border { StrokeThickness = 0, StrokeShape = new RoundRectangle { CornerRadius = radius } };
        top.SetDynamicResource(BackgroundColorProperty, main ? "Accent" : "Surface");
        _face.Children.Add(top);
        if (icon is null)
        {
            _label = new Label
            {
                Text = text,
                FontFamily = "FredokaSemiBold",
                FontSize = fontSize,
                MaxLines = 1,
                LineBreakMode = LineBreakMode.TailTruncation,
                HorizontalOptions = LayoutOptions.Center,
                VerticalOptions = LayoutOptions.Center,
                Margin = new Thickness(8, 0),
            };
            _label.SetDynamicResource(Label.TextColorProperty, main ? "OnAccent" : "Text");
            AutomationProperties.SetIsInAccessibleTree(_label, false);
            _face.Children.Add(_label);
        }
        else
        {
            _face.Children.Add(icon);
        }

        // A see through system button on top keeps keyboard, controller and screen reader support.
        _touch = new Button { BackgroundColor = Colors.Transparent, BorderWidth = 0, CornerRadius = (int)radius };
        SemanticProperties.SetDescription(_touch, text);
        _touch.Pressed += (_, _) => _face.TranslationY = _depth - 1;
        _touch.Released += (_, _) => _face.TranslationY = 0;
        _touch.Clicked += (_, _) =>
        {
            ServiceHelper.Get<Feedback>().Play(Sfx.Click);
            onClick();
        };

        Children.Add(edge);
        Children.Add(_face);
        Children.Add(_touch);
    }

    public string Text
    {
        get => _label?.Text ?? "";
        set
        {
            if (_label is not null)
            {
                _label.Text = value;
            }

            SemanticProperties.SetDescription(_touch, value);
        }
    }

    public bool CanPress
    {
        get => _touch.IsEnabled;
        set
        {
            _touch.IsEnabled = value;
            Opacity = value ? 1 : 0.5;
        }
    }
}

/// <summary>A recessed track with one raised choice.</summary>
public sealed class Segments : Border
{
    public Segments(IReadOnlyList<string> options, int selected, Action<int> onSelect, int columns = 0)
    {
        columns = columns > 0 ? columns : options.Count;
        StrokeThickness = 0;
        StrokeShape = new RoundRectangle { CornerRadius = 16 };
        Padding = 4;
        SetDynamicResource(BackgroundColorProperty, "Track");
        var grid = new Grid { ColumnSpacing = 4, RowSpacing = 4 };
        for (int i = 0; i < columns; i++)
        {
            grid.ColumnDefinitions.Add(new ColumnDefinition(GridLength.Star));
        }

        var buttons = new List<Button>();
        void Paint(int chosen)
        {
            for (int i = 0; i < buttons.Count; i++)
            {
                buttons[i].SetDynamicResource(BackgroundColorProperty, i == chosen ? "Chosen" : "Track");
                buttons[i].SetDynamicResource(Button.TextColorProperty, i == chosen ? "Text" : "Muted");
                SemanticProperties.SetDescription(buttons[i], i == chosen ? $"{options[i]}, selected" : options[i]);
            }
        }

        for (int i = 0; i < options.Count; i++)
        {
            int index = i;
            if (i % columns == 0)
            {
                grid.RowDefinitions.Add(new RowDefinition(GridLength.Auto));
            }

            var button = new Button { Text = options[i], FontFamily = "FredokaSemiBold", FontSize = 16, CornerRadius = 12, MinimumHeightRequest = 48, Padding = new Thickness(4, 0), BorderWidth = 0 };
            button.Clicked += (_, _) =>
            {
                Paint(index);
                onSelect(index);
                ServiceHelper.Get<Feedback>().Play(Sfx.Click);
            };
            buttons.Add(button);
            grid.Add(button, i % columns, i / columns);
        }

        Paint(selected);
        Content = grid;
    }
}

public static class Kit
{
    public static ToyButton Primary(string text, Action onClick) => new(text, main: true, onClick, height: 62, fontSize: 21);

    public static ToyButton Secondary(string text, Action onClick) => new(text, main: false, onClick, fontSize: 18);

    public static ToyButton Icon(string name, string icon, Action onClick) =>
        new(name, main: false, onClick, Icons.View(icon), height: 48) { WidthRequest = 48, HorizontalOptions = LayoutOptions.End, VerticalOptions = LayoutOptions.Start };

    public static Label Title(string text) => Text(text, 30, "Text", "FredokaSemiBold");

    public static Label Heading(string text) => Text(text, 22, "Text", "FredokaSemiBold");

    public static Label Body(string text) => Text(text, 17, "Muted", "FredokaRegular");

    public static Label Strong(string text) => Text(text, 17, "Text", "FredokaMedium");

    private static Label Text(string text, double size, string color, string font)
    {
        var label = new Label { Text = text, FontSize = size, FontFamily = font };
        label.SetDynamicResource(Label.TextColorProperty, color);
        return label;
    }

    /// <summary>Two texts at the two ends of a row.</summary>
    public static Grid Row(View left, View right)
    {
        left.VerticalOptions = right.VerticalOptions = LayoutOptions.Center;
        var row = new Grid { ColumnDefinitions = { new ColumnDefinition(GridLength.Star), new ColumnDefinition(GridLength.Auto) }, ColumnSpacing = 12 };
        row.Add(left);
        row.Add(right, 1);
        return row;
    }

    public static Border Panel(View content, string color = "SurfaceRaised")
    {
        var panel = new Border { Content = content, Padding = new Thickness(16, 14), StrokeThickness = 0, StrokeShape = new RoundRectangle { CornerRadius = 16 } };
        panel.SetDynamicResource(VisualElement.BackgroundColorProperty, color);
        return panel;
    }

    /// <summary>
    /// Keeps content from growing wider than <paramref name="widest"/> on big screens. The side space changes after
    /// the layout pass, not during it, because a change in the middle leaves the content cut off at the bottom.
    /// </summary>
    public static void Centre(VisualElement area, double widest, double least, Action<double> setSides)
    {
        setSides(least);
        area.SizeChanged += (_, _) => area.Dispatcher.Dispatch(() =>
        {
            if (area.Width > 0)
            {
                setSides(Math.Max(least, (area.Width - widest) / 2));
            }
        });
    }

    /// <summary>Two equal columns.</summary>
    public static Grid Pair(View left, View right)
    {
        var grid = new Grid { ColumnDefinitions = { new ColumnDefinition(GridLength.Star), new ColumnDefinition(GridLength.Star) }, ColumnSpacing = 12 };
        grid.Add(left);
        grid.Add(right, 1);
        return grid;
    }
}

/// <summary>Ready made sheets for the common cases.</summary>
public static class Dialogs
{
    /// <summary>The sheet host of the page on screen.</summary>
    public static SheetHost? CurrentHost =>
        (Shell.Current?.CurrentPage ?? Application.Current?.Windows.FirstOrDefault()?.Page) is IHasSheetHost page ? page.Sheets : null;

    public static async Task AlertAsync(string title, string message, string ok = "OK")
    {
        if (CurrentHost is { } host)
        {
            await host.ShowAsync<object>(title, message, h => [Kit.Primary(ok, () => h.Close(null))]);
        }
    }

    public static async Task<bool> ConfirmAsync(string title, string message, string confirm, string cancel = "Cancel") =>
        CurrentHost is { } host && await host.ShowAsync<bool>(title, message, h =>
        [
            Kit.Primary(confirm, () => h.Close(true)),
            Kit.Secondary(cancel, () => h.Close(false)),
        ]);

    public static async Task<string?> PromptAsync(string title, string message, string placeholder, string ok, int maxLength = 20)
    {
        if (CurrentHost is not { } host)
        {
            return null;
        }

        return await host.ShowAsync<string>(title, message, h =>
        {
            var entry = new Entry
            {
                Placeholder = placeholder,
                MaxLength = maxLength,
                FontSize = 22,
                FontFamily = "FredokaSemiBold",
                HorizontalTextAlignment = TextAlignment.Center,
                Keyboard = Keyboard.Create(KeyboardFlags.CapitalizeCharacter),
            };
            var box = new Border { Content = entry, Padding = new Thickness(12, 4), StrokeThickness = 0, StrokeShape = new RoundRectangle { CornerRadius = 16 } };
            box.SetDynamicResource(VisualElement.BackgroundColorProperty, "Chosen");
            entry.Completed += (_, _) => h.Close(entry.Text);
            entry.Loaded += (_, _) => entry.Focus();
            return [box, Kit.Primary(ok, () => h.Close(entry.Text)), Kit.Secondary("Cancel", () => h.Close(null))];
        });
    }
}
