namespace TheSnake.Core.Tests;

[TestClass]
public sealed class ChallengeCodeTests
{
    [TestMethod]
    public void RoundTripsEveryRetroLevelAndVariant()
    {
        foreach (var variant in Enum.GetValues<RetroVariant>())
        {
            for (int level = 1; level <= 9; level++)
            {
                var setup = Arenas.Retro(123456, level, variant);
                string code = ChallengeCode.Encode(setup);
                Assert.AreEqual(8, code.Length);
                Assert.IsTrue(ChallengeCode.TryDecode(code, out var decoded), code);
                Assert.AreEqual(setup.Seed, decoded.Seed);
                Assert.AreEqual(level, decoded.RetroLevel);
                Assert.AreEqual(variant, decoded.Variant);
                Assert.AreEqual(RuleSet.Retro, decoded.Rules);
            }
        }
    }

    [TestMethod]
    public void RoundTripsModernBoards()
    {
        var daily = Arenas.DailyRun(new DateOnly(2026, 10, 22));
        Assert.IsTrue(ChallengeCode.TryDecode(ChallengeCode.Encode(daily), out var d));
        Assert.AreEqual(daily.Seed, d.Seed);
        Assert.IsFalse(d.WeeklyObstacles);

        var weekly = Arenas.WeeklyArena(new DateOnly(2026, 10, 22));
        Assert.IsTrue(ChallengeCode.TryDecode(ChallengeCode.Encode(weekly), out var w));
        Assert.IsTrue(w.WeeklyObstacles);
        CollectionAssert.AreEquivalent(weekly.Obstacles.ToList(), w.Obstacles.ToList());
    }

    [TestMethod]
    public void RejectsAWrongCharacter()
    {
        string code = ChallengeCode.Encode(Arenas.DailyRun(new DateOnly(2026, 10, 22)));
        int rejected = 0;
        for (int i = 0; i < code.Length; i++)
        {
            char replacement = code[i] == 'A' ? 'B' : 'A';
            string broken = code[..i] + replacement + code[(i + 1)..];
            if (!ChallengeCode.TryDecode(broken, out _)) rejected++;
        }

        // A 6 bit check misses about 1 in 64 random changes. Most single changes must fail.
        Assert.IsTrue(rejected >= 6, $"only {rejected} of 8 broken codes were rejected");
        Assert.IsFalse(ChallengeCode.TryDecode("SHORT", out _));
        Assert.IsFalse(ChallengeCode.TryDecode("UUUUUUUU", out _));
    }

    [TestMethod]
    public void AcceptsLowerCaseAndLookalikes()
    {
        string code = ChallengeCode.Encode(Arenas.Retro(99, 3, RetroVariant.Box));
        Assert.IsTrue(ChallengeCode.TryDecode(code.ToLowerInvariant(), out _));
        Assert.IsTrue(ChallengeCode.TryDecode(code[..4] + "-" + code[4..], out _));
    }
}

[TestClass]
public sealed class SeedTests
{
    [TestMethod]
    public void DailySeedIsStablePerDayAndChangesNextDay()
    {
        var day = new DateOnly(2026, 12, 31);
        Assert.AreEqual(Seeds.Daily(day), Seeds.Daily(day));
        Assert.AreNotEqual(Seeds.Daily(day), Seeds.Daily(day.AddDays(1)));
        Assert.IsTrue(Seeds.Daily(day) <= Seeds.SeedMask);
    }

    [TestMethod]
    public void WeeklySeedIsTheSameAcrossTheIsoWeek()
    {
        var monday = new DateOnly(2026, 10, 19);
        Assert.AreEqual(Seeds.Weekly(monday), Seeds.Weekly(monday.AddDays(6)));
        Assert.AreNotEqual(Seeds.Weekly(monday), Seeds.Weekly(monday.AddDays(7)));
        Assert.AreEqual("2026-W43", Seeds.WeekKey(monday));
    }
}

[TestClass]
public sealed class ProgressionTests
{
    private static readonly DateOnly Day = new(2026, 10, 22);

    [TestMethod]
    public void MissionsAreTheSameForEveryoneOnADay()
    {
        var a = new PlayerProgress();
        var b = new PlayerProgress();
        Progression.EnsureMissions(a, Day);
        Progression.EnsureMissions(b, Day);
        Assert.AreEqual(3, a.Missions.Count);
        CollectionAssert.AreEqual(a.Missions.Select(m => m.Text).ToList(), b.Missions.Select(m => m.Text).ToList());
        Assert.AreEqual(3, a.Missions.Select(m => m.Kind).Distinct().Count());
    }

    [TestMethod]
    public void RunGivesBestAndAStarPerMission()
    {
        var progress = new PlayerProgress();
        var reward = Progression.ApplyRun(progress, new RunSummary(GameMode.Endless, "endless", 1500, 70, 5, 3, 6), Day);
        Assert.IsTrue(reward.NewBest);
        Assert.AreEqual(1500, progress.Best["endless"]);
        Assert.AreEqual(progress.Missions.Count(m => m.Done), progress.MissionStars);
        Assert.IsTrue(progress.MissionStars >= 2, "a big run completes nearly every mission");
        Assert.AreEqual(0, reward.Stars, "stars for levels only come from levels");
    }

    private static RunReward Clear(PlayerProgress progress, int level, int score)
        => Progression.ApplyRun(progress, new RunSummary(GameMode.Level, $"level:{level}", score, Levels.GoalFor(level), 1, 0, 0,
            level, Cleared: true, Levels.GoalFor(level)), Day);

    [TestMethod]
    public void ClearingALevelGrowsTheTrailOnceAndKeepsTheBestStars()
    {
        var progress = new PlayerProgress();
        Assert.AreEqual(1, progress.CurrentLevel);
        var first = Clear(progress, 1, Levels.CleanScore(5));
        Assert.IsTrue(first.TrailGrew);
        Assert.AreEqual(3, first.Stars);
        Assert.AreEqual(2, progress.CurrentLevel);

        var again = Clear(progress, 1, 50);
        Assert.IsFalse(again.TrailGrew);
        Assert.AreEqual(1, again.Stars);
        Assert.AreEqual(3, progress.LevelStars[1]);

        var failed = Progression.ApplyRun(progress, new RunSummary(GameMode.Level, "level:2", 40, 3, 1, 0, 0, 2, false, 7), Day);
        Assert.IsFalse(failed.TrailGrew);
        Assert.AreEqual(2, progress.CurrentLevel);
    }

    [TestMethod]
    public void ModesOpenAsTheTrailReachesThem()
    {
        var progress = new PlayerProgress();
        for (int level = 1; level <= 8; level++)
        {
            Clear(progress, level, 10);
        }

        Assert.IsFalse(Progression.IsOpen(progress, Progression.DailyRun));
        var reward = Clear(progress, 9, 10);
        CollectionAssert.Contains(reward.StopsOpened.ToList(), Progression.DailyRun);
        Assert.IsTrue(Progression.IsOpen(progress, Progression.DailyRun));
        Assert.IsFalse(Progression.IsOpen(progress, Progression.WeeklyArena));
    }

    [TestMethod]
    public void OnlyFirstDailyRunIsRankedAndStreakGrows()
    {
        var progress = new PlayerProgress();
        var first = Progression.ApplyRun(progress, new RunSummary(GameMode.DailyRun, "daily", 300, 10, 2, 0, 0), Day);
        var second = Progression.ApplyRun(progress, new RunSummary(GameMode.DailyRun, "daily", 900, 30, 2, 0, 0), Day);
        Assert.IsTrue(first.RankedDaily);
        Assert.IsFalse(second.RankedDaily);
        Assert.AreEqual(300, progress.DailyScoreToday);
        Assert.AreEqual(1, progress.StreakDays);

        Progression.ApplyRun(progress, new RunSummary(GameMode.DailyRun, "daily", 10, 1, 1, 0, 0), Day.AddDays(1));
        Assert.AreEqual(2, progress.StreakDays);
        Progression.ApplyRun(progress, new RunSummary(GameMode.DailyRun, "daily", 10, 1, 1, 0, 0), Day.AddDays(5));
        Assert.AreEqual(1, progress.StreakDays, "missed days reset the streak");
    }

    [TestMethod]
    public void SevenDayStreakEarnsAFreezeThatSavesAMissedDay()
    {
        var progress = new PlayerProgress();
        for (int i = 0; i < 7; i++)
        {
            Progression.ApplyRun(progress, new RunSummary(GameMode.DailyRun, "daily", 10, 1, 1, 0, 0), Day.AddDays(i));
        }

        Assert.AreEqual(7, progress.StreakDays);
        Assert.AreEqual(1, progress.StreakFreezes);
        Progression.ApplyRun(progress, new RunSummary(GameMode.DailyRun, "daily", 10, 1, 1, 0, 0), Day.AddDays(8));
        Assert.AreEqual(8, progress.StreakDays);
        Assert.AreEqual(0, progress.StreakFreezes);
    }

    [TestMethod]
    public void LooksOpenWithStars()
    {
        var progress = new PlayerProgress { MissionStars = 9 };
        Assert.IsTrue(Progression.IsLookOpen(progress, "Night"));
        Assert.IsFalse(Progression.IsLookOpen(progress, "Felt"));
        var reward = Clear(progress, 1, 10);
        CollectionAssert.Contains(reward.LooksOpened.ToList(), "Felt");
        Assert.IsFalse(Progression.IsLookOpen(progress, "Beach"));
    }

    [TestMethod]
    public void PeopleWhoPlayedBeforeTheTrailKeepEverythingOpen()
    {
        var old = System.Text.Json.JsonSerializer.Deserialize<PlayerProgress>("""{"Xp":480,"Best":{"endless":250},"TotalRuns":4,"StreakDays":2,"Missions":[{"Kind":0,"Target":25,"Progress":3,"RewardXp":50}]}""")!;
        Progression.Upgrade(old);
        Assert.IsTrue(old.EarlyPlayer);
        Assert.AreEqual(250, old.Best["endless"]);
        Assert.IsTrue(Progression.Stops.All(s => Progression.IsOpen(old, s)));
        Assert.IsTrue(Progression.LookUnlocks.All(l => Progression.IsLookOpen(old, l.Look)));

        var fresh = new PlayerProgress();
        Progression.Upgrade(fresh);
        fresh.TotalRuns = 9;
        Progression.Upgrade(fresh);
        Assert.IsFalse(fresh.EarlyPlayer, "new players earn the trail");
    }

    [TestMethod]
    public void ProgressSurvivesSaveAndLoad()
    {
        var progress = new PlayerProgress();
        Clear(progress, 1, 150);
        var copy = System.Text.Json.JsonSerializer.Deserialize<PlayerProgress>(System.Text.Json.JsonSerializer.Serialize(progress))!;
        Assert.AreEqual(progress.CurrentLevel, copy.CurrentLevel);
        Assert.AreEqual(progress.TotalStars, copy.TotalStars);
    }
}
