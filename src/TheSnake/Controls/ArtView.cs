using SkiaSharp;
using SkiaSharp.Views.Maui;
using SkiaSharp.Views.Maui.Controls;
using TheSnake.Rendering;
using TheSnake.Ui;

namespace TheSnake.Controls;

/// <summary>A small still picture drawn in code: the table top, the trail, result art, stars and icons.</summary>
public class ArtView : SKCanvasView
{
    private static ToyBox? s_toys;
    private readonly Action<SKCanvas, ToyBox, Look, float, float> _draw;

    public ArtView(Action<SKCanvas, ToyBox, Look, float, float> draw, bool input = false)
    {
        _draw = draw;
        EnableTouchEvents = input; // Without this Android passes touches on to whatever is underneath.
        Loaded += (_, _) => { ThemeManager.Changed += OnThemeChanged; InvalidateSurface(); };
        Unloaded += (_, _) => ThemeManager.Changed -= OnThemeChanged;
    }

    public static ToyBox Toys => s_toys ??= new ToyBox(SceneView.Density);

    /// <summary>A tap, in dp.</summary>
    public event Action<float, float>? Tapped;

    /// <summary>Draws in this look instead of the app's look.</summary>
    public Look? Look { get; set; }

    /// <summary>
    /// A canvas has no natural size, and asking Android for one can return a huge number. It takes the size it
    /// was given, or fills the space it is placed in.
    /// </summary>
    protected override Size MeasureOverride(double widthConstraint, double heightConstraint)
    {
        base.MeasureOverride(widthConstraint, heightConstraint);
        return DesiredSize = new Size(
            Math.Max(0, WidthRequest) + Margin.HorizontalThickness,
            Math.Max(0, HeightRequest) + Margin.VerticalThickness);
    }

    private void OnThemeChanged(object? sender, EventArgs e) => InvalidateSurface();

    protected override void OnPaintSurface(SKPaintSurfaceEventArgs e)
    {
        var canvas = e.Surface.Canvas;
        canvas.Clear(SKColors.Transparent);
        if (Width <= 0 || Height <= 0)
        {
            return;
        }

        canvas.Scale(e.Info.Width / (float)Width);
        _draw(canvas, Toys, Look ?? ThemeManager.Current, (float)Width, (float)Height);
    }

    protected override void OnTouch(SKTouchEventArgs e)
    {
        e.Handled = true;
        if (e.ActionType == SKTouchAction.Released)
        {
            Tapped?.Invoke(e.Location.X / SceneView.Density, e.Location.Y / SceneView.Density);
        }
    }

    public static ArtView Table() => new((c, toys, look, w, h) => GameScene.DrawTable(c, toys, look, w, h));
}

/// <summary>Simple line icons on a 24 by 24 grid, drawn in the text colour.</summary>
public static class Icons
{
    public const string Settings = "M4 7h9M17 7h3M4 17h3M11 17h9M13 4v6M9 14v6";
    public const string Pause = "M8 5v14M16 5v14";
    public const string Back = "M15 5l-7 7 7 7";
    public const string Star = "M12 3.6l2.6 5.3 5.8.8-4.2 4.1 1 5.8-5.2-2.7-5.2 2.7 1-5.8L3.6 9.7l5.8-.8z";

    public static ArtView View(string icon, double size = 24)
    {
        var path = SKPath.ParseSvgPathData(icon);
        return new ArtView((c, toys, look, w, _) =>
        {
            c.Scale(w / 24);
            c.DrawPath(path, toys.Line(SKColor.Parse(look.Text), 2.2f));
        })
        {
            WidthRequest = size,
            HeightRequest = size,
            HorizontalOptions = LayoutOptions.Center,
            VerticalOptions = LayoutOptions.Center,
        };
    }
}
