namespace TheSnake.Core.Tests;

[TestClass]
public sealed class LevelTests
{
    /// <summary>Every free square must be reachable and have a way in and a way out.</summary>
    private static void AssertOpen(GameSetup setup, string name)
    {
        GridPoint? Next(GridPoint p, Direction d)
        {
            var n = p.Step(d);
            if (setup.Wrap)
            {
                n = new GridPoint((n.X + setup.Width) % setup.Width, (n.Y + setup.Height) % setup.Height);
            }

            bool inside = n.X >= 0 && n.Y >= 0 && n.X < setup.Width && n.Y < setup.Height;
            return inside && !setup.Obstacles.Contains(n) ? n : null;
        }

        var seen = new HashSet<GridPoint> { setup.Start };
        var queue = new Queue<GridPoint>(seen);
        while (queue.TryDequeue(out var p))
        {
            var exits = Enum.GetValues<Direction>().Select(d => Next(p, d)).OfType<GridPoint>().ToList();
            Assert.IsTrue(exits.Count >= 2, $"{name}: dead end at {p}");
            foreach (var n in exits.Where(seen.Add))
            {
                queue.Enqueue(n);
            }
        }

        Assert.AreEqual(setup.Width * setup.Height - setup.Obstacles.Count, seen.Count, $"{name}: some squares cannot be reached");
        Assert.IsFalse(setup.Obstacles.Any(o => Arenas.IsStartZone(o, setup.Width, setup.Height)), $"{name}: start is blocked");
    }

    [TestMethod]
    public void EveryLevelIsPlayable()
    {
        for (int n = 1; n <= 200; n++)
        {
            var level = Levels.Get(n, 1);
            Assert.AreEqual(16, level.Setup.Width);
            Assert.AreEqual(20, level.Setup.Height);
            Assert.IsTrue(level.Goal is >= 5 and <= 25, $"level {n} goal {level.Goal}");
            Assert.AreEqual(n % 5 != 0, level.Setup.Wrap);
            AssertOpen(level.Setup, $"level {n}");
        }
    }

    [TestMethod]
    public void WeeklyBoardsHaveNoTraps()
    {
        for (uint seed = 0; seed < 400; seed++)
        {
            AssertOpen(Arenas.WeeklyArena(seed * 7919, GameMode.WeeklyArena), $"seed {seed}");
        }
    }

    [TestMethod]
    public void LevelSevenMatchesTheDesign()
    {
        Assert.AreEqual(5, Levels.GoalFor(1));
        Assert.AreEqual(15, Levels.GoalFor(7));
        Assert.AreEqual(650, Levels.CleanScore(15));
        Assert.AreEqual(3, Levels.Stars(15, 520));
        Assert.AreEqual(2, Levels.Stars(15, 519));
        Assert.AreEqual(1, Levels.Stars(15, 150));
    }

    [TestMethod]
    public void EatingTheGoalWinsTheLevel()
    {
        var setup = Levels.Get(1, 3).Setup;
        var engine = new GameEngine(setup);
        var events = TickEvents.None;
        for (int i = 0; i < 5000 && !engine.IsOver; i++)
        {
            Steer(engine);
            events = engine.Tick();
        }

        Assert.IsTrue(engine.IsWon);
        Assert.IsTrue(events.HasFlag(TickEvents.Won));
        Assert.AreEqual(5, engine.FoodsEaten);
        Assert.IsTrue(engine.Score < 1000, "clearing a level does not add the full board bonus");
        Assert.AreEqual(TickEvents.None, engine.Tick());
    }

    [TestMethod]
    public void FruitIsAboutTwoSecondsAway()
    {
        // Average steps to a random square on a board that wraps, at the starting speed.
        var setup = Arenas.Endless(1);
        double steps = setup.Width / 4.0 + setup.Height / 4.0;
        double seconds = steps * GameEngine.ModernStartTickMs / 1000;
        Assert.IsTrue(seconds < 2.1, $"{seconds:F2} s");
        Assert.IsTrue(seconds * 1000 < GameEngine.ComboWindowMs, "combos work from the first fruit");
    }

    private static void Steer(GameEngine e)
    {
        var h = e.Head;
        var f = e.Food;
        var want = h.X != f.X ? (f.X > h.X ? Direction.Right : Direction.Left) : f.Y > h.Y ? Direction.Down : Direction.Up;
        if (want == e.Heading.Opposite())
        {
            want = e.Heading.TurnRight();
        }

        e.QueueTurn(want);
    }
}
