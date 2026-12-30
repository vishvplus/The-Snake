using System.Text;

namespace TheSnake.Core;

/// <summary>A turn, and the tick it was made on.</summary>
public readonly record struct TurnTaken(int Tick, Direction Direction);

/// <summary>The best run on one board, saved as its turns only. Playing them again gives the same run.</summary>
public sealed class GhostRecord
{
    public string Key { get; set; } = "";

    public uint Seed { get; set; }

    public int Score { get; set; }

    /// <summary>For each turn, the ticks since the turn before it and a letter: "12U3L".</summary>
    public string Turns { get; set; } = "";
}

/// <summary>The player's best runs on boards that stay the same, newest last.</summary>
public sealed class GhostBook
{
    public const int MaxRuns = 10;

    public List<GhostRecord> Runs { get; set; } = [];

    /// <summary>Only boards that are the same every time. A pot is about when you bank, so it has no ghost.</summary>
    public static bool Suits(GameSetup setup) =>
        setup.Mode is GameMode.DailyRun or GameMode.WeeklyArena or GameMode.Challenge && !setup.Bank;

    /// <summary>Keeps a finished run if it is the best on its board. Returns true if it was kept.</summary>
    public bool Offer(string key, GameEngine run)
    {
        var old = Runs.Find(g => g.Key == key);
        if (!Suits(run.Setup) || run.Score <= 0 || (old is not null && old.Seed == run.Setup.Seed && old.Score >= run.Score))
        {
            return false;
        }

        Runs.RemoveAll(g => g.Key == key);
        Runs.Add(new GhostRecord { Key = key, Seed = run.Setup.Seed, Score = run.Score, Turns = Ghost.Pack(run.TurnsTaken) });
        if (Runs.Count > MaxRuns)
        {
            Runs.RemoveRange(0, Runs.Count - MaxRuns);
        }

        return true;
    }

    /// <summary>The ghost for this board, or null. A run that no longer plays out the same is not shown.</summary>
    public Ghost? Find(string key, GameSetup setup)
    {
        var record = Runs.Find(g => g.Key == key && g.Seed == setup.Seed);
        if (record is null || !Suits(setup) || Ghost.Unpack(record.Turns) is not { } turns)
        {
            return null;
        }

        var check = new Ghost(setup, turns);
        check.Finish();
        return check.Run.Score == record.Score ? new Ghost(setup, turns) : null;
    }
}

/// <summary>Plays an earlier run again next to the current one.</summary>
public sealed class Ghost
{
    /// <summary>Far longer than any real run, so a damaged save can never loop forever.</summary>
    private const int MaxTicks = 100_000;

    private const string Letters = "URDL";

    private readonly IReadOnlyList<TurnTaken> _turns;
    private int _next;

    public Ghost(GameSetup setup, IReadOnlyList<TurnTaken> turns)
    {
        Run = new GameEngine(setup);
        _turns = turns;
    }

    public GameEngine Run { get; }

    /// <summary>How far the ghost is into its next square, from 0 to 1.</summary>
    public float Slide { get; private set; }

    /// <summary>Plays up to this moment of the run.</summary>
    public void Advance(double ms)
    {
        while (!Run.IsOver && Run.ElapsedMs + Run.TickLengthMs <= ms)
        {
            Step();
        }

        Slide = Run.IsOver ? 0 : (float)Math.Clamp((ms - Run.ElapsedMs) / Run.TickLengthMs, 0, 1);
    }

    internal void Finish()
    {
        while (!Run.IsOver && Run.Ticks < MaxTicks)
        {
            Step();
        }
    }

    private void Step()
    {
        if (_next < _turns.Count && _turns[_next].Tick == Run.Ticks + 1)
        {
            Run.QueueTurn(_turns[_next++].Direction);
        }

        Run.Tick();
    }

    public static string Pack(IReadOnlyList<TurnTaken> turns)
    {
        var text = new StringBuilder();
        int last = 0;
        foreach (var turn in turns)
        {
            text.Append(turn.Tick - last).Append(Letters[(int)turn.Direction]);
            last = turn.Tick;
        }

        return text.ToString();
    }

    public static List<TurnTaken>? Unpack(string text)
    {
        var turns = new List<TurnTaken>();
        int tick = 0, gap = 0;
        foreach (char c in text)
        {
            if (char.IsAsciiDigit(c))
            {
                gap = gap * 10 + (c - '0');
                if (gap > MaxTicks)
                {
                    return null;
                }
            }
            else if (Letters.IndexOf(c) is >= 0 and var letter && gap > 0)
            {
                tick += gap;
                gap = 0;
                turns.Add(new TurnTaken(tick, (Direction)letter));
            }
            else
            {
                return null;
            }
        }

        return turns;
    }
}
