using System.Text.Json;
using TheSnake.Core;

namespace TheSnake.Services;

/// <summary>Loads and saves <see cref="PlayerProgress"/> as JSON in Preferences (covered by Android Auto Backup).</summary>
public sealed class ProgressStore
{
    private const string Key = "progress";
    private const string GhostKey = "ghosts";

    public PlayerProgress Progress { get; private set; } = Load();

    /// <summary>Best runs on boards that stay the same, to race against.</summary>
    public GhostBook Ghosts { get; } = LoadGhosts();

    public event EventHandler? Changed;

    public void Save()
    {
        Preferences.Default.Set(Key, JsonSerializer.Serialize(Progress));
        Changed?.Invoke(this, EventArgs.Empty);
    }

    public void SaveGhosts() => Preferences.Default.Set(GhostKey, JsonSerializer.Serialize(Ghosts));

    private static GhostBook LoadGhosts()
    {
        try
        {
            string json = Preferences.Default.Get(GhostKey, "");
            return string.IsNullOrEmpty(json) ? new GhostBook() : JsonSerializer.Deserialize<GhostBook>(json) ?? new GhostBook();
        }
        catch (JsonException)
        {
            return new GhostBook();
        }
    }

    private static PlayerProgress Load()
    {
        PlayerProgress progress;
        try
        {
            string json = Preferences.Default.Get(Key, "");
            progress = string.IsNullOrEmpty(json) ? new PlayerProgress() : JsonSerializer.Deserialize<PlayerProgress>(json) ?? new PlayerProgress();
        }
        catch (JsonException)
        {
            progress = new PlayerProgress();
        }

        Progression.Upgrade(progress);
        return progress;
    }
}
