using SkiaSharp;
using TheSnake.Core;
using TheSnake.Core.Battle;

namespace TheSnake.Rendering;

/// <summary>
/// Draws a Nearby Battle. Every player has a paint and a bead pattern, so snakes can be told apart without
/// relying on colour, and your own snake is labelled.
/// </summary>
public sealed class BattleScene : IDisposable
{
    private static readonly (string Main, string Accent)[] Paints =
        [("#2F9A4C", "#2F9A4C"), ("#D0392B", "#FBE3B4"), ("#2F7FC1", "#123A5E"), ("#F0A92E", "#7A3F1D")];

    private readonly BodyPath _path = new();
    private readonly List<GameScene.Bead> _beads = [];
    private readonly HashSet<(int U, int V)> _tiles = [];
    private ToyBox _toys = new(1);

    public BattleSnapshot? Snapshot { get; set; }

    public Look Look { get; set; } = Look.Toy;

    /// <summary>The clock, with a row for up to four players under it.</summary>
    private const float HudHeight = 98;

    public GameLayout Layout { get; private set; } = GameLayout.For(432, 700, BattleEngine.BoardWidth, BattleEngine.BoardHeight, false, false);

    public int LocalPlayer { get; set; }

    /// <summary>Your own next direction, drawn at once while the host catches up.</summary>
    public Direction? LocalHeading { get; set; }

    /// <summary>How far through the current tick we are, from 0 to 1.</summary>
    public float Slide { get; set; }

    public Direction? Held { get; set; }

    public bool ReduceMotion { get; set; }

    /// <summary>How many closed rings the still picture shows. When this is out of date, it has to be painted again.</summary>
    public int StillRings { get; private set; }

    public static string PatternName(int player) => (player % 4) switch
    {
        0 => "plain beads",
        1 => "striped",
        2 => "dark pairs",
        _ => "one dark bead in four",
    };

    /// <summary>A short row of a player's beads, to show who is who.</summary>
    public static void DrawSample(SKCanvas c, ToyBox toys, int player, int count, float height)
    {
        for (int i = 0; i < count; i++)
        {
            // With only two beads, show one of each paint.
            int bead = count == 2 ? i * 3 : i;
            toys.Bead(c, 7.5f + i * 13, height / 2, 0, SKColor.Parse(IsAccent(player, bead) ? Paints[player % 4].Accent : Paints[player % 4].Main), 18, 11);
        }
    }

    private static bool IsAccent(int player, int bead) => (player % 4) switch
    {
        1 => bead % 2 == 1,
        2 => bead % 4 >= 2,
        3 => bead % 4 == 3,
        _ => false,
    };

    public void Resize(float width, float height, float density, bool pad, bool leftHand)
    {
        if (Math.Abs(_toys.Density - density) > 0.01f)
        {
            _toys.Dispose();
            _toys = new ToyBox(density);
        }

        Layout = GameLayout.For(width, height, Snapshot?.Width ?? BattleEngine.BoardWidth, Snapshot?.Height ?? BattleEngine.BoardHeight, pad, leftHand, HudHeight);
    }

    public void DrawStill(SKCanvas c)
    {
        GameScene.DrawTable(c, _toys, Look, Layout.Width, Layout.Height);
        BoardArt.Draw(c, _toys, Look, Layout, Snapshot?.Width ?? BattleEngine.BoardWidth, Snapshot?.Height ?? BattleEngine.BoardHeight, wrap: true, new HashSet<GridPoint>());
        StillRings = Snapshot?.Rings ?? 0;
        if (StillRings > 0)
        {
            BoardArt.DrawClosed(c, _toys, Look, Layout, Snapshot!.Width, Snapshot.Height, StillRings);
        }
    }

    public void DrawPad(SKCanvas c) => GameScene.DrawPad(c, _toys, Look, Layout, Held, "");

    public void DrawBoard(SKCanvas c)
    {
        if (Snapshot is not { } s)
        {
            return;
        }

        float cell = Layout.Cell;
        c.Save();
        BoardArt.Enter(c, Layout, s.Width);
        c.ClipRect(new SKRect(-5, -5, s.Width * cell + 5, s.Height * cell + 5));
        if (s.ClosingInMs is { } closing)
        {
            // The next ring is marked before it closes. It pulses once a second, or stays still with less motion.
            float pulse = ReduceMotion ? 0.5f : 0.5f + 0.5f * MathF.Cos((closing - Slide * BattleEngine.TickMs) / 1000f * MathF.PI * 2);
            var warn = (Look.Lcd ? SKColor.Parse(Look.Text) : SKColor.Parse("#D8362A")).WithAlpha((byte)(70 + 80 * pulse));
            int r = s.Rings;
            var outer = new SKRect(r * cell, r * cell, (s.Width - r) * cell, (s.Height - r) * cell);
            var inside = outer;
            inside.Inflate(-cell, -cell);
            c.Save();
            c.ClipRect(inside, SKClipOperation.Difference);
            c.DrawRect(outer, _toys.Fill(warn));
            c.Restore();
        }

        for (int i = 0; i < s.Foods.Count; i++)
        {
            var f = s.Foods[i];
            float x = (f.X + 0.5f) * cell, y = (f.Y + 0.5f) * cell;
            c.Save();
            if (Layout.Landscape)
            {
                c.RotateDegrees(90, x, y);
            }

            // The kind follows the square, so a fruit does not change when another one is eaten.
            _toys.Fruit(c, f.X * 7 + f.Y, x, y, cell * 0.44f);
            c.Restore();
        }

        for (int i = 0; i < s.Snakes.Count; i++)
        {
            if (i != LocalPlayer)
            {
                DrawSnake(c, s, i, cell);
            }
        }

        SKPoint? you = LocalPlayer >= 0 && LocalPlayer < s.Snakes.Count ? DrawSnake(c, s, LocalPlayer, cell) : null;
        c.Restore();
        if (you is { } at && s.Snakes[LocalPlayer].Alive)
        {
            var (x, y) = Layout.Landscape ? (at.Y, s.Width * cell - at.X) : (at.X, at.Y);
            _toys.Text(c, "You", Math.Clamp(Layout.BoardX + x, Layout.BoardX + 20, Layout.BoardX + Layout.BoardWidth - 20),
                Layout.BoardY + y + (y < cell * 2 ? cell * 1.4f : -cell * 1.2f), 16, SKColor.Parse(Look.Text));
        }
    }

    private SKPoint? DrawSnake(SKCanvas c, BattleSnapshot s, int index, float cell)
    {
        var snake = s.Snakes[index];
        if (snake.Body.Count == 0)
        {
            return null;
        }

        var heading = index == LocalPlayer && LocalHeading is { } own && snake.Alive ? own : snake.Heading;
        float slide = snake.Alive && s.Status == BattleStatus.Running ? Math.Clamp(Slide, 0, 1) : 0;
        var gray = SKColor.Parse("#8C8172");
        var main = snake.Dropped ? gray : SKColor.Parse(Paints[index % 4].Main);
        var accent = snake.Dropped ? gray : SKColor.Parse(Paints[index % 4].Accent);
        if (Look.Lcd && !snake.Dropped)
        {
            main = ToyBox.Mix(main, SKColors.Black, 0.35f);
        }

        _path.Build(snake.Body, heading, slide, s.Width, s.Height);
        GameScene.Lay(_path, Math.Min(snake.Body.Count - 1, _path.Length), [], _beads, main, accent, i => IsAccent(index, i));
        var (dx, dy) = heading.Delta();
        GameScene.DrawBody(c, _toys, _beads, _path, _path.Head, MathF.Atan2(dy, dx), main,
            new HeadPose(snake.Dropped ? Mood.Hurt : Mood.Calm, dx, dy), cell, s.Width, s.Height, true, 1, _tiles);
        float hx = ((_path.Head.X % s.Width) + s.Width) % s.Width, hy = ((_path.Head.Y % s.Height) + s.Height) % s.Height;
        return new SKPoint((hx + 0.5f) * cell, (hy + 0.5f) * cell);
    }

    public void Dispose() => _toys.Dispose();
}
