using SkiaSharp;
using TheSnake.Rendering;
using TheSnake.Services;

namespace TheSnake.Ui;

/// <summary>Pushes the chosen look's colours into the app resources so every screen and sheet follows it.</summary>
public static class ThemeManager
{
    public static Look Current { get; private set; } = Look.Toy;

    public static event EventHandler? Changed;

    public static void ApplySaved()
    {
        var settings = ServiceHelper.Get<AppSettings>();
        Apply(Look.Get(settings.Look).WithPaint(settings.Paint));
    }

    public static void Apply(Look look)
    {
        if (Application.Current is not { } app)
        {
            return;
        }

        Current = look;
        var r = app.Resources;
        r["Bg"] = Color.FromArgb(look.Table);
        r["Surface"] = Color.FromArgb(look.Surface);
        r["SurfaceRaised"] = Color.FromArgb(look.Panel);
        r["Stroke"] = Color.FromArgb(look.Edge);
        r["Accent"] = Color.FromArgb(look.Accent);
        r["AccentEdge"] = Color.FromArgb(look.AccentEdge);
        r["OnAccent"] = Color.FromArgb(look.OnAccent);
        r["Text"] = Color.FromArgb(look.Text);
        r["Muted"] = Color.FromArgb(look.Muted);
        r["Track"] = Color.FromArgb(look.Track);
        r["Chosen"] = Color.FromArgb(look.Chosen);
        app.UserAppTheme = look.IsLight ? AppTheme.Light : AppTheme.Dark;

#if ANDROID
        // Dark status bar icons on light looks, light icons on dark ones.
        if (Platform.CurrentActivity?.Window is { } window
            && AndroidX.Core.View.WindowCompat.GetInsetsController(window, window.DecorView) is { } controller)
        {
            controller.AppearanceLightStatusBars = look.IsLight;
            controller.AppearanceLightNavigationBars = look.IsLight;

            // Android 15 and later draw the page behind the bars. Older versions need their colour set, and can
            // only show dark icons on a light navigation bar from Android 8.1.
            if (!OperatingSystem.IsAndroidVersionAtLeast(35))
            {
                var table = Android.Graphics.Color.ParseColor(look.Table);
                window.SetStatusBarColor(table);
                if (OperatingSystem.IsAndroidVersionAtLeast(27))
                {
                    window.SetNavigationBarColor(table);
                }
            }
        }
#endif

        Changed?.Invoke(null, EventArgs.Empty);
    }
}
