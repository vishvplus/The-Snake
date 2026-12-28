namespace TheSnake.Core;

/// <summary>One step on the trail: eat a set number of fruit on a 16 by 20 board.</summary>
public sealed record LevelSpec(int Number, int Goal, GameSetup Setup)
{
    /// <summary>The score from eating every fruit with an unbroken combo and no bonuses.</summary>
    public int CleanScore => Levels.CleanScore(Goal);

    public int Stars(int score) => Levels.Stars(Goal, score);
}

/// <summary>
/// The level trail. It never ends: goals and speed rise in waves of five and then level off, and the board
/// layouts repeat in a new order. Every fifth level has solid walls instead of gaps to slip through.
/// </summary>
public static class Levels
{
    private const int Width = Arenas.StandardWidth;
    private const int Height = Arenas.StandardHeight;

    /// <summary>Board layouts for the first ten levels, hand ordered so each one adds a single new idea.</summary>
    private static readonly int[] Opening = [0, 0, 1, 2, 0, 3, 0, 4, 5, 1];

    public const int LayoutCount = 8;

    public static LevelSpec Get(int number, uint seed)
    {
        number = Math.Max(1, number);
        bool walls = HasWalls(number);
        var setup = new GameSetup(GameMode.Level, RuleSet.Modern, Width, Height, Wrap: !walls, Layout(LayoutFor(number)), seed,
            GoalFruits: GoalFor(number), StartTickMs: Math.Max(140, 218 - 3 * number));
        return new LevelSpec(number, setup.GoalFruits, setup);
    }

    public static bool HasWalls(int number) => number % 5 == 0;

    /// <summary>5 fruit on level 1, 15 on level 7, then waves between 12 and 25.</summary>
    public static int GoalFor(int number) => number <= 7
        ? 5 + (int)Math.Round((number - 1) * 10 / 6.0)
        : Math.Min(25, 12 + (number - 8) % 5 * 2 + Math.Min(5, (number - 8) / 10));

    public static int LayoutFor(int number) =>
        number <= Opening.Length ? Opening[number - 1] : (number * 3 + number / LayoutCount) % LayoutCount;

    public static int CleanScore(int goal)
    {
        int score = 0;
        for (int i = 1; i <= goal; i++)
        {
            score += 10 * Math.Min(i, GameEngine.MaxCombo);
        }

        return score;
    }

    /// <summary>One star for clearing it, two for 55 percent of the clean score, three for 80 percent.</summary>
    public static int Stars(int goal, int score)
    {
        int clean = CleanScore(goal);
        return score * 100 >= clean * 80 ? 3 : score * 100 >= clean * 55 ? 2 : 1;
    }

    /// <summary>Wooden blocks on the board. Every layout leaves the start clear and has no dead ends.</summary>
    public static IReadOnlySet<GridPoint> Layout(int index)
    {
        var cells = new HashSet<GridPoint>();
        void Box(int x0, int y0, int x1, int y1)
        {
            for (int x = x0; x <= x1; x++)
            {
                for (int y = y0; y <= y1; y++)
                {
                    cells.Add(new GridPoint(x, y));
                }
            }
        }

        switch (index)
        {
            case 1: // Four posts.
                Box(3, 4, 4, 5); Box(11, 4, 12, 5); Box(3, 14, 4, 15); Box(11, 14, 12, 15);
                break;
            case 2: // Two long bars.
                Box(4, 5, 11, 5); Box(4, 14, 11, 14);
                break;
            case 3: // Side rails.
                Box(3, 3, 3, 7); Box(12, 3, 12, 7); Box(3, 13, 3, 16); Box(12, 13, 12, 16);
                break;
            case 4: // Four corners.
                Box(2, 3, 4, 3); Box(2, 3, 2, 5); Box(11, 3, 13, 3); Box(13, 3, 13, 5);
                Box(2, 16, 4, 16); Box(2, 14, 2, 16); Box(11, 16, 13, 16); Box(13, 14, 13, 16);
                break;
            case 5: // Two gates.
                Box(0, 5, 5, 5); Box(10, 5, 15, 5); Box(0, 14, 5, 14); Box(10, 14, 15, 14);
                break;
            case 6: // A centre post above and below.
                Box(7, 3, 8, 6); Box(7, 13, 8, 16);
                break;
            case 7: // Stepping stones.
                Box(2, 3, 3, 3); Box(5, 5, 6, 5); Box(8, 7, 9, 7); Box(12, 4, 13, 4);
                Box(12, 16, 13, 16); Box(9, 14, 10, 14); Box(6, 12, 7, 12); Box(2, 15, 3, 15);
                break;
        }

        return cells;
    }
}
