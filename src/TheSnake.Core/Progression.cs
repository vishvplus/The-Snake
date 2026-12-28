using System.Text.Json.Serialization;

namespace TheSnake.Core;

public enum MissionKind
{
    EatFood,
    ReachCombo,
    UsePowerUps,
    ScoreInOneRun,
    PlayRuns,
    NearMisses,
}

public sealed class Mission
{
    public MissionKind Kind { get; set; }

    public int Target { get; set; }

    public int Progress { get; set; }

    public bool Done => Progress >= Target;

    public string Text => Kind switch
    {
        MissionKind.EatFood => $"Eat {Target} fruit",
        MissionKind.ReachCombo => $"Reach combo x{Target}",
        MissionKind.UsePowerUps => $"Use {Target} power ups",
        MissionKind.ScoreInOneRun => $"Score {Target} in one run",
        MissionKind.PlayRuns => $"Play {Target} runs",
        _ => $"Get {Target} near misses",
    };
}

/// <summary>Everything the player has earned. Saved as JSON.</summary>
public sealed class PlayerProgress
{
    /// <summary>Which version of the save this is. 0 means it was written before the level trail (0.3 or older).</summary>
    public int Version { get; set; }

    /// <summary>True for people who played before the trail. Everything they could already use stays open.</summary>
    public bool EarlyPlayer { get; set; }

    /// <summary>Best stars for each cleared level.</summary>
    public Dictionary<int, int> LevelStars { get; set; } = [];

    /// <summary>One star for each mission done.</summary>
    public int MissionStars { get; set; }

    public Dictionary<string, int> Best { get; set; } = [];

    public string MissionsDate { get; set; } = "";

    public List<Mission> Missions { get; set; } = [];

    public string LastDailyDate { get; set; } = "";

    public int DailyScoreToday { get; set; }

    public int StreakDays { get; set; }

    public int StreakFreezes { get; set; }

    public int TotalRuns { get; set; }

    public int TotalFoods { get; set; }

    /// <summary>The next level to play, which is also where the snake's head sits on the trail.</summary>
    [JsonIgnore]
    public int CurrentLevel => LevelStars.Count == 0 ? 1 : LevelStars.Keys.Max() + 1;

    [JsonIgnore]
    public int TotalStars => LevelStars.Values.Sum() + MissionStars;
}

public sealed record RunSummary(GameMode Mode, string BestKey, int Score, int FoodsEaten, int MaxCombo, int PowerUpsTaken, int NearMisses,
    int Level = 0, bool Cleared = false, int Goal = 0);

public sealed record RunReward(
    bool NewBest,
    int PreviousBest,
    int Stars,
    bool TrailGrew,
    IReadOnlyList<Mission> MissionsCompleted,
    IReadOnlyList<string> LooksOpened,
    IReadOnlyList<TrailStop> StopsOpened,
    bool RankedDaily);

/// <summary>A mode that opens when the snake reaches a level on the trail.</summary>
public sealed record TrailStop(string Name, int Level);

public static class Progression
{
    public const int SaveVersion = 4;

    public static readonly TrailStop DailyRun = new("Daily Run", 10);
    public static readonly TrailStop WeeklyArena = new("Weekly Arena", 15);
    public static readonly TrailStop NearbyBattle = new("Nearby Battle", 20);

    public static readonly IReadOnlyList<TrailStop> Stops = [DailyRun, WeeklyArena, NearbyBattle];

    /// <summary>Looks and the stars that open each one. All earned by playing, never sold.</summary>
    public static readonly IReadOnlyList<(string Look, int Stars)> LookUnlocks =
        [("Toy", 0), ("Night", 0), ("Felt", 10), ("Beach", 25), ("Retro 97", 40)];

    public static bool IsOpen(PlayerProgress progress, TrailStop stop) =>
        progress.EarlyPlayer || progress.CurrentLevel >= stop.Level;

    public static bool IsLookOpen(PlayerProgress progress, string look) =>
        progress.EarlyPlayer || LookUnlocks.Any(l => l.Look == look && progress.TotalStars >= l.Stars);

    /// <summary>Brings an older save up to date. People who already played keep every mode and look open.</summary>
    public static void Upgrade(PlayerProgress progress)
    {
        if (progress.Version >= SaveVersion)
        {
            return;
        }

        progress.EarlyPlayer = progress.TotalRuns > 0;
        progress.Version = SaveVersion;
    }

    /// <summary>Makes sure today's three missions exist. They are the same for every player on a UTC day.</summary>
    public static void EnsureMissions(PlayerProgress progress, DateOnly utcToday)
    {
        string key = utcToday.ToString("yyyy-MM-dd");
        if (progress.MissionsDate == key && progress.Missions.Count == 3)
        {
            return;
        }

        progress.MissionsDate = key;
        progress.Missions = PickMissions(new SeedRandom(Seeds.Daily(utcToday) ^ 0x5EED), 3);
    }

    public static RunReward ApplyRun(PlayerProgress progress, RunSummary run, DateOnly utcToday)
    {
        EnsureMissions(progress, utcToday);
        var looksBefore = LookUnlocks.Where(l => IsLookOpen(progress, l.Look)).Select(l => l.Look).ToList();
        var stopsBefore = Stops.Where(s => IsOpen(progress, s)).ToList();
        int levelBefore = progress.CurrentLevel;

        progress.TotalRuns++;
        progress.TotalFoods += run.FoodsEaten;

        var completed = new List<Mission>();
        foreach (var mission in progress.Missions.Where(m => !m.Done))
        {
            mission.Progress = mission.Kind switch
            {
                MissionKind.EatFood => mission.Progress + run.FoodsEaten,
                MissionKind.ReachCombo => Math.Max(mission.Progress, run.MaxCombo),
                MissionKind.UsePowerUps => mission.Progress + run.PowerUpsTaken,
                MissionKind.ScoreInOneRun => Math.Max(mission.Progress, run.Score),
                MissionKind.PlayRuns => mission.Progress + 1,
                _ => mission.Progress + run.NearMisses,
            };

            if (mission.Done)
            {
                mission.Progress = mission.Target;
                progress.MissionStars++;
                completed.Add(mission);
            }
        }

        bool rankedDaily = false;
        if (run.Mode == GameMode.DailyRun)
        {
            string today = utcToday.ToString("yyyy-MM-dd");
            if (progress.LastDailyDate != today)
            {
                rankedDaily = true;
                UpdateStreak(progress, utcToday);
                progress.LastDailyDate = today;
                progress.DailyScoreToday = run.Score;
            }
        }

        progress.Best.TryGetValue(run.BestKey, out int previousBest);
        bool newBest = run.Score > previousBest;
        if (newBest)
        {
            progress.Best[run.BestKey] = run.Score;
        }

        int stars = 0;
        if (run is { Mode: GameMode.Level, Cleared: true })
        {
            stars = Levels.Stars(run.Goal, run.Score);
            progress.LevelStars[run.Level] = Math.Max(stars, progress.LevelStars.GetValueOrDefault(run.Level));
        }

        return new RunReward(newBest, previousBest, stars, progress.CurrentLevel > levelBefore, completed,
            LookUnlocks.Where(l => IsLookOpen(progress, l.Look)).Select(l => l.Look).Except(looksBefore).ToList(),
            Stops.Where(s => IsOpen(progress, s)).Except(stopsBefore).ToList(), rankedDaily);
    }

    public static bool HasPlayedDailyToday(PlayerProgress progress, DateOnly utcToday) =>
        progress.LastDailyDate == utcToday.ToString("yyyy-MM-dd");

    private static void UpdateStreak(PlayerProgress progress, DateOnly today)
    {
        if (DateOnly.TryParse(progress.LastDailyDate, out var last))
        {
            int gap = today.DayNumber - last.DayNumber;
            if (gap == 1)
            {
                progress.StreakDays++;
            }
            else if (gap == 2 && progress.StreakFreezes > 0)
            {
                progress.StreakFreezes--;
                progress.StreakDays++;
            }
            else if (gap > 1)
            {
                progress.StreakDays = 1;
            }
        }
        else
        {
            progress.StreakDays = 1;
        }

        if (progress.StreakDays > 0 && progress.StreakDays % 7 == 0)
        {
            progress.StreakFreezes = Math.Min(2, progress.StreakFreezes + 1);
        }
    }

    private static List<Mission> PickMissions(SeedRandom random, int count)
    {
        var kinds = Enum.GetValues<MissionKind>().ToList();
        var result = new List<Mission>();
        while (result.Count < count && kinds.Count > 0)
        {
            var kind = kinds[random.Next(kinds.Count)];
            kinds.Remove(kind);
            int tier = random.Next(3);
            int target = kind switch
            {
                MissionKind.EatFood => new[] { 25, 40, 60 }[tier],
                MissionKind.ReachCombo => new[] { 3, 4, 5 }[tier],
                MissionKind.UsePowerUps => new[] { 1, 2, 3 }[tier],
                MissionKind.ScoreInOneRun => new[] { 300, 600, 1000 }[tier],
                MissionKind.PlayRuns => new[] { 3, 5, 8 }[tier],
                _ => new[] { 2, 4, 6 }[tier],
            };
            result.Add(new Mission { Kind = kind, Target = target });
        }

        return result;
    }
}
