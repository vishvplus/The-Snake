using TheSnake.Controls;
using TheSnake.Services;

namespace TheSnake.Ui;

/// <summary>A page on the wooden table, with room for sheets on top and a short fade when it opens.</summary>
public abstract class ToyPage : ContentPage, IHasSheetHost
{
    private readonly Grid _root;
    private bool _shown;

    protected ToyPage(bool table = true)
    {
        Shell.SetNavBarIsVisible(this, false);
        SetDynamicResource(BackgroundColorProperty, "Bg");
        _root = new Grid { SafeAreaEdges = SafeAreaEdges.None };
        if (table)
        {
            _root.Children.Add(ArtView.Table());
        }

        _root.Children.Add(Layer);
        _root.Children.Add(Sheets);
        Content = _root;
    }

    public SheetHost Sheets { get; } = new();

    /// <summary>The page's own content, kept clear of the status bar and the gesture bar.</summary>
    protected Grid Layer { get; } = new() { SafeAreaEdges = new SafeAreaEdges(SafeAreaRegions.Container) };

    protected override void OnAppearing()
    {
        base.OnAppearing();
        if (_shown || ServiceHelper.Get<AppSettings>().ReduceMotion)
        {
            return;
        }

        _shown = true;
        Layer.Opacity = 0;
        _ = Layer.FadeToAsync(1, 160, Easing.CubicOut);
    }

    protected override bool OnBackButtonPressed() => Sheets.HandleBack() || base.OnBackButtonPressed();
}
