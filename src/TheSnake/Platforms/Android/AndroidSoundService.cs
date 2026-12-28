using Android.Media;
using TheSnake.Services;

namespace TheSnake.Platforms.Android;

/// <summary>
/// Plays the wooden knocks through SoundPool, which keeps them ready in memory so they start without delay.
/// They use the media volume.
/// </summary>
public sealed class AndroidSoundService : ISoundService
{
    private readonly Dictionary<(Sfx, int), int> _ids = [];
    private readonly HashSet<int> _ready = [];
    private SoundPool? _pool;

    public AndroidSoundService() => _ = Task.Run(Load);

    private void Load()
    {
        try
        {
            var attributes = new AudioAttributes.Builder()!.SetUsage(AudioUsageKind.Game)!.SetContentType(AudioContentType.Sonification)!.Build();
            var pool = new SoundPool.Builder()!.SetMaxStreams(6)!.SetAudioAttributes(attributes)!.Build()!;
            pool.LoadComplete += (_, e) =>
            {
                lock (_ids)
                {
                    _ready.Add(e.SampleId);
                }
            };
            string folder = Path.Combine(FileSystem.CacheDirectory, "wood1");
            Directory.CreateDirectory(folder);
            foreach (var sound in Enum.GetValues<Sfx>())
            {
                for (int step = 1; step <= (sound == Sfx.Eat ? 5 : 1); step++)
                {
                    string file = Path.Combine(folder, $"{sound}{step}.wav");
                    File.WriteAllBytes(file, WoodSounds.Wav(sound, step));
                    int id = pool.Load(file, 1);
                    lock (_ids)
                    {
                        _ids[(sound, step)] = id;
                    }
                }
            }

            _pool = pool;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or Java.Lang.RuntimeException)
        {
            // Sound is optional. The game plays on without it.
        }
    }

    public void Play(Sfx sound, int step)
    {
        int id;
        lock (_ids)
        {
            if (!_ids.TryGetValue((sound, sound == Sfx.Eat ? Math.Clamp(step, 1, 5) : 1), out id) || !_ready.Contains(id))
            {
                return;
            }
        }

        _pool?.Play(id, 1, 1, 1, 0, 1);
    }
}
