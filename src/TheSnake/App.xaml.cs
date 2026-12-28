using TheSnake.Services;

namespace TheSnake;

public partial class App : Application
{
    public App()
    {
        InitializeComponent();
        UserAppTheme = AppTheme.Light;
    }

    /// <summary>Raised when the app goes to the background, so a running game can pause.</summary>
    public static event EventHandler? WentToBackground;

    /// <summary>Raised when the app is in front again, so the board can be drawn afresh.</summary>
    public static event EventHandler? CameBack;

    protected override Window CreateWindow(IActivationState? activationState)
    {
        Ui.ThemeManager.ApplySaved();
        var window = new Window(new AppShell());
        window.Deactivated += (_, _) => WentToBackground?.Invoke(this, EventArgs.Empty);
        window.Stopped += (_, _) => WentToBackground?.Invoke(this, EventArgs.Empty);
        window.Activated += (_, _) => CameBack?.Invoke(this, EventArgs.Empty);
        window.Resumed += (_, _) => _ = ServiceHelper.Get<IStoreService>().RefreshAsync();
        return window;
    }
}
