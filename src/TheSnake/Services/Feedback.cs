namespace TheSnake.Services;

public enum Sfx
{
    Eat,
    Turn,
    Golden,
    PowerUp,
    Critter,
    NearMiss,
    Death,
    Click,
    Win,
}

public interface ISoundService
{
    /// <param name="step">For fruit: the combo, which raises the note.</param>
    void Play(Sfx sound, int step);
}

/// <summary>Sound and vibration, each respecting its own setting.</summary>
public sealed class Feedback(ISoundService sound, AppSettings settings)
{
    public void Play(Sfx sfx, int step = 1)
    {
        if (settings.Sound)
        {
            sound.Play(sfx, step);
        }
    }

    public void Tick()
    {
        if (!settings.Vibration)
        {
            return;
        }

        try
        {
            HapticFeedback.Default.Perform(HapticFeedbackType.Click);
        }
        catch (FeatureNotSupportedException)
        {
        }
    }

    public void Buzz(int milliseconds)
    {
        if (!settings.Vibration)
        {
            return;
        }

        try
        {
            Microsoft.Maui.Devices.Vibration.Default.Vibrate(TimeSpan.FromMilliseconds(milliseconds));
        }
        catch (FeatureNotSupportedException)
        {
        }
    }
}
