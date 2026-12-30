namespace TheSnake.Core.Tests;

[TestClass]
public sealed class BankAndGhostTests
{
    /// <summary>Plays towards the fruit, and stays alive where it easily can.</summary>
    private static GameEngine Play(GameSetup setup, int ticks, Func<GameEngine, bool>? stop = null)
    {
        var e = new GameEngine(setup);
        for (int i = 0; i < ticks && !e.IsOver && stop?.Invoke(e) != true; i++)
        {
            Steer(e);
            e.Tick();
        }

        return e;
    }

    private static void Steer(GameEngine e)
    {
        GridPoint? Next(Direction d)
        {
            var p = e.Head.Step(d);
            if (!e.Setup.Wrap && (p.X < 0 || p.Y < 0 || p.X >= e.Setup.Width || p.Y >= e.Setup.Height))
            {
                return null;
            }

            p = new GridPoint((p.X + e.Setup.Width) % e.Setup.Width, (p.Y + e.Setup.Height) % e.Setup.Height);
            return e.IsObstacle(p) || e.IsOccupiedBySnake(p) ? null : p;
        }

        var best = new[] { e.Heading, e.Heading.TurnLeft(), e.Heading.TurnRight() }
            .Where(d => Next(d) is not null).OrderBy(d => Next(d)!.Value.ManhattanTo(e.Food)).Cast<Direction?>().FirstOrDefault();
        if (best is { } d2)
        {
            e.QueueTurn(d2);
        }
    }

    private static void Crash(GameEngine e)
    {
        // Circling on the spot always ends in the body once the snake is long enough.
        for (int i = 0; i < 400 && !e.IsOver; i++)
        {
            e.QueueTurn(e.Heading.TurnRight());
            e.Tick();
        }
    }

    [TestMethod]
    public void EachFruitInThePotIsWorthMoreThanTheLast()
    {
        var e = Play(Arenas.BankIt(5), 2000, g => g.FoodsEaten == 3);
        Assert.AreEqual(0, e.Score, "nothing counts until it is banked");
        Assert.AreEqual(10 + 20 + 30, e.Pot - e.NearMisses * 5);
        Assert.AreEqual(1, e.MaxComboReached, "the pot replaces the combo");
    }

    [TestMethod]
    public void BankingKeepsThePotAndStartsSmallAgain()
    {
        var e = Play(Arenas.BankIt(5), 2000, g => g.FoodsEaten == 3);
        int pot = e.Pot;
        Assert.AreEqual(pot, e.BankPot());
        Assert.AreEqual(pot, e.Score);
        Assert.AreEqual(0, e.Pot);
        Assert.AreEqual(0, e.BankPot(), "an empty pot banks nothing");
        while (e.FoodsEaten == 3)
        {
            Steer(e);
            e.Tick();
        }

        Assert.AreEqual(10, e.Pot - e.NearMisses * 5);
    }

    [TestMethod]
    public void ACrashLosesThePotButNotTheBank()
    {
        var e = Play(Arenas.BankIt(5), 2000, g => g.FoodsEaten == 5);
        e.BankPot();
        int banked = e.Score;
        while (e.FoodsEaten < 8)
        {
            Steer(e);
            e.Tick();
        }

        Crash(e);
        Assert.IsTrue(e.IsDead);
        Assert.AreEqual(banked, e.Score);
        Assert.IsTrue(e.LostPot > 0);
        Assert.AreEqual(0, e.BankPot(), "too late to bank");
    }

    [TestMethod]
    public void OtherModesHaveNoPot()
    {
        var e = Play(Arenas.Endless(5), 2000, g => g.FoodsEaten == 3);
        Assert.IsTrue(e.Score > 0);
        Assert.AreEqual(0, e.Pot);
        Assert.AreEqual(0, e.BankPot());
    }

    [TestMethod]
    public void BankItSharesAsACode()
    {
        var setup = Arenas.BankIt(12345);
        Assert.IsTrue(ChallengeCode.TryDecode(ChallengeCode.Encode(setup), out var copy));
        Assert.IsTrue(copy.Bank);
        Assert.AreEqual(GameMode.Challenge, copy.Mode);
        Assert.AreEqual(setup.Seed, copy.Seed);
    }

    [TestMethod]
    public void AGhostPlaysTheWholeRunAgain()
    {
        foreach (var setup in new[] { Arenas.DailyRun(new DateOnly(2026, 12, 30)), Arenas.WeeklyArena(new DateOnly(2026, 12, 30)), Arenas.Retro(9, 7, RetroVariant.Rails) with { Mode = GameMode.Challenge } })
        {
            var run = Play(setup, 1500);
            Crash(run);
            Assert.IsTrue(run.IsOver && run.FoodsEaten > 5, $"{setup.Mode} needs a real run");
            var book = new GhostBook();
            Assert.IsTrue(book.Offer("k", run));

            var json = System.Text.Json.JsonSerializer.Serialize(book);
            var ghost = System.Text.Json.JsonSerializer.Deserialize<GhostBook>(json)!.Find("k", setup);
            Assert.IsNotNull(ghost);
            Assert.AreEqual(0, ghost.Run.Ticks, "it waits at the start");
            for (double ms = 0; ms <= run.ElapsedMs + 1000; ms += 16)
            {
                ghost.Advance(ms);
                Assert.IsTrue(ghost.Run.ElapsedMs <= ms || ghost.Run.IsOver);
            }

            Assert.AreEqual(run.Score, ghost.Run.Score);
            Assert.AreEqual(run.Ticks, ghost.Run.Ticks);
            CollectionAssert.AreEqual(run.Snake.ToList(), ghost.Run.Snake.ToList());
        }
    }

    [TestMethod]
    public void OnlyTheBestRunOnTheSameBoardIsKept()
    {
        var today = Arenas.DailyRun(new DateOnly(2026, 12, 30));
        var tomorrow = Arenas.DailyRun(new DateOnly(2026, 12, 31));
        var good = Play(today, 3000, g => g.FoodsEaten == 8);
        var weak = Play(today, 3000, g => g.FoodsEaten == 2);
        Crash(good);
        Crash(weak);
        var book = new GhostBook();
        Assert.IsTrue(book.Offer("daily", weak));
        Assert.IsTrue(book.Offer("daily", good));
        Assert.IsFalse(book.Offer("daily", weak));
        Assert.AreEqual(1, book.Runs.Count);
        Assert.IsNull(book.Find("daily", tomorrow), "yesterday's ghost has no place on today's board");
        var next = Play(tomorrow, 3000, g => g.FoodsEaten == 2);
        Assert.IsTrue(book.Offer("daily", next), "a new day starts fresh, even with a lower score");
    }

    [TestMethod]
    public void NewBoardsEachTimeAndBankItHaveNoGhost()
    {
        Assert.IsFalse(GhostBook.Suits(Arenas.Endless(1)));
        Assert.IsFalse(GhostBook.Suits(Arenas.BankIt(1) with { Mode = GameMode.Challenge }));
        Assert.IsTrue(GhostBook.Suits(Arenas.Endless(1) with { Mode = GameMode.Challenge }));
    }

    [TestMethod]
    public void DamagedOrOutdatedGhostsAreIgnored()
    {
        var setup = Arenas.DailyRun(new DateOnly(2026, 12, 30));
        GhostBook Book(int score, string turns) => new() { Runs = [new GhostRecord { Key = "d", Seed = setup.Seed, Score = score, Turns = turns }] };
        Assert.IsNull(Book(10, "zz").Find("d", setup));
        Assert.IsNull(Book(10, "99999999999U").Find("d", setup));
        Assert.IsNull(Book(999_999, "3U").Find("d", setup), "the score must match what the turns give");
    }

    [TestMethod]
    public void TheBookStaysSmall()
    {
        var book = new GhostBook();
        for (uint i = 1; i <= 14; i++)
        {
            var run = Play(Arenas.Endless(i) with { Mode = GameMode.Challenge }, 3000, g => g.FoodsEaten == 2);
            book.Offer("c" + i, run);
        }

        Assert.AreEqual(GhostBook.MaxRuns, book.Runs.Count);
        Assert.AreEqual("c14", book.Runs[^1].Key);
    }
}
