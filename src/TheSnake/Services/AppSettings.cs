namespace TheSnake.Services;

public enum ControlScheme
{
    Swipe = 0,
    DPad = 2,
}

/// <summary>Player settings, stored with MAUI Preferences.</summary>
public sealed class AppSettings
{
    private readonly IPreferences _prefs = Preferences.Default;

    public bool Sound
    {
        get => _prefs.Get("settings.sound", true);
        set => _prefs.Set("settings.sound", value);
    }

    public bool Vibration
    {
        get => _prefs.Get("settings.vibration", true);
        set => _prefs.Set("settings.vibration", value);
    }

    /// <summary>The round pad, or swiping. The old thumb taps setting now means the pad.</summary>
    public ControlScheme Controls
    {
        get => _prefs.Get("settings.controls", (int)ControlScheme.DPad) == (int)ControlScheme.Swipe ? ControlScheme.Swipe : ControlScheme.DPad;
        set => _prefs.Set("settings.controls", (int)value);
    }

    public bool LeftHand
    {
        get => _prefs.Get("settings.leftHand", false);
        set => _prefs.Set("settings.leftHand", value);
    }

    /// <summary>The chosen look. Names from older versions fall back to Toy.</summary>
    public string Look
    {
        get => Rendering.Look.Get(_prefs.Get("settings.look", "Toy")).Name;
        set => _prefs.Set("settings.look", value);
    }

    /// <summary>The snake's paint, an index into Look.Paints.</summary>
    public int Paint
    {
        get => _prefs.Get("settings.paint", 0);
        set => _prefs.Set("settings.paint", value);
    }

    public bool ReduceMotion
    {
        get => _prefs.Get("settings.reduceMotion", false);
        set => _prefs.Set("settings.reduceMotion", value);
    }

    /// <summary>Shows your best run on the same board as a faint snake.</summary>
    public bool Ghost
    {
        get => _prefs.Get("settings.ghost", true);
        set => _prefs.Set("settings.ghost", value);
    }

    public bool Purist
    {
        get => _prefs.Get("settings.purist", false);
        set => _prefs.Set("settings.purist", value);
    }

    public int RetroLevel
    {
        get => _prefs.Get("game.retroLevel", 5);
        set => _prefs.Set("game.retroLevel", value);
    }

    public int RetroVariant
    {
        get => _prefs.Get("game.retroVariant", 0);
        set => _prefs.Set("game.retroVariant", value);
    }

    public int BreakReminderMinutes
    {
        get => _prefs.Get("settings.breakMinutes", 0);
        set => _prefs.Set("settings.breakMinutes", value);
    }
}
