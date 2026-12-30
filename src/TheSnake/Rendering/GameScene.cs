using SkiaSharp;
using TheSnake.Core;

namespace TheSnake.Rendering;

/// <summary>
/// Everything drawn while playing. <see cref="DrawStill"/> paints the table and board once,
/// <see cref="DrawBoard"/> paints the score, snake and fruit each frame, and <see cref="DrawPad(SKCanvas)"/> the round pad.
/// The snake is always drawn sliding into the square it enters next, so a turn shows on the very next frame.
/// </summary>
public sealed class GameScene : IDisposable
{
    /// <summary>Long enough to see what happened, short enough to be back in the game within a second.</summary>
    public const float EndDelayMs = 600;
    public const float WinDelayMs = 700;

    private const float BeadGap = 0.74f;
    private const float FirstBead = 0.86f;

    private readonly BodyPath _path = new();
    private readonly List<Bead> _beads = [];
    private readonly BodyPath _ghostPath = new();
    private readonly List<Bead> _ghostBeads = [];
    private readonly List<float> _swallows = [];
    private readonly List<Pop> _pops = [];
    private readonly HashSet<(int U, int V)> _tiles = [];
    private ToyBox _toys = new(1);
    private GameEngine? _engine;
    private float _length;
    private float _fruitAge = 1000;
    private float _clock;
    private bool _scattered;

    public Look Look { get; set; } = Look.Toy;

    public GameLayout Layout { get; private set; } = GameLayout.For(432, 860, 16, 20, true, false);

    public bool ReduceMotion { get; set; }

    /// <summary>Shown beside the pad while waiting for the first move.</summary>
    public string Hint { get; set; } = "";

    public Direction? Held { get; set; }

    /// <summary>The score to beat in modes without a fruit goal.</summary>
    public int Best { get; set; }

    /// <summary>Your best run on this board, playing along, or null.</summary>
    public Ghost? Ghost { get; set; }

    /// <summary>How far the head is into its next square, from 0 to 1.</summary>
    public float Slide { get; set; }

    public GameEngine? Engine
    {
        get => _engine;
        set
        {
            _engine = value;
            _length = (value?.Snake.Count ?? 1) - 1;
            _swallows.Clear();
            _pops.Clear();
            _beads.Clear();
            _scattered = false;
            _fruitAge = 1000;
            Slide = 0;
            Held = null;
        }
    }

    public void Resize(float width, float height, float density, bool pad, bool leftHand)
    {
        if (Math.Abs(_toys.Density - density) > 0.01f)
        {
            _toys.Dispose();
            _toys = new ToyBox(density);
        }

        var setup = _engine?.Setup;
        Layout = GameLayout.For(width, height, setup?.Width ?? Arenas.StandardWidth, setup?.Height ?? Arenas.StandardHeight, pad, leftHand,
            GameLayout.HudHeight + (setup?.Bank == true && width > height ? GameLayout.BankHeight : 0));
    }

    /// <summary>Reacts to what happened on a tick.</summary>
    public void Notice(TickEvents events, int points)
    {
        if (_engine is null)
        {
            return;
        }

        if (events.HasFlag(TickEvents.Ate) || events.HasFlag(TickEvents.AteGolden))
        {
            _swallows.Add(0);
        }

        if (events.HasFlag(TickEvents.Ate))
        {
            _fruitAge = 0;
        }

        if (events.HasFlag(TickEvents.PowerUpTaken))
        {
            Say(_engine.ActivePower is { } p ? PowerName(p.Kind) : "Shorter");
        }
        else if (events.HasFlag(TickEvents.NearMiss) && !events.HasFlag(TickEvents.Ate))
        {
            Say("Close +5");
        }
        else if (points > 0)
        {
            Say($"+{points}");
        }

        if (events.HasFlag(TickEvents.Died))
        {
            Scatter();
        }
    }

    /// <summary>Shows what was just banked.</summary>
    public void NoticeBank(int points) => Say($"Banked {points:N0}");

    public static string PowerName(PowerUpKind kind) => kind switch
    {
        PowerUpKind.SlowTime => "Slow time",
        PowerUpKind.Phase => "Pass through",
        PowerUpKind.Magnet => "Magnet",
        PowerUpKind.Double => "Double points",
        _ => "Shorter",
    };

    private void Say(string text)
    {
        if (_pops.Count > 2)
        {
            _pops.RemoveAt(0);
        }

        _pops.Add(new Pop(_engine!.Head.X, _engine.Head.Y, text, 0));
    }

    private void Scatter()
    {
        if (ReduceMotion || Look.Lcd || _beads.Count == 0)
        {
            return;
        }

        _scattered = true;
        var random = Random.Shared;
        float Spread(float size) => (random.NextSingle() - 0.5f) * size;
        for (int i = 0; i < _beads.Count; i++)
        {
            _beads[i] = _beads[i] with { Vx = Spread(0.35f), Vy = Spread(0.35f), Vr = Spread(0.024f) };
        }
    }

    public void Advance(float dt)
    {
        _clock += dt;
        _fruitAge += dt;
        for (int i = _pops.Count - 1; i >= 0; i--)
        {
            _pops[i] = _pops[i] with { Age = _pops[i].Age + dt };
            if (_pops[i].Age > 750)
            {
                _pops.RemoveAt(i);
            }
        }

        if (_engine is null)
        {
            return;
        }

        _length += (_engine.Snake.Count - 1 - _length) * Math.Min(1, dt / 160);
        for (int i = _swallows.Count - 1; i >= 0; i--)
        {
            _swallows[i] += dt / 70;
            if (_swallows[i] > _length)
            {
                _swallows.RemoveAt(i);
            }
        }

        if (_scattered)
        {
            float slow = MathF.Pow(0.93f, dt / 16);
            for (int i = 0; i < _beads.Count; i++)
            {
                var b = _beads[i];
                _beads[i] = b with
                {
                    X = b.X + b.Vx * dt / 16, Y = b.Y + b.Vy * dt / 16, Angle = b.Angle + b.Vr * dt,
                    Vx = b.Vx * slow, Vy = b.Vy * slow, Vr = b.Vr * slow,
                };
            }
        }
    }

    public void DrawStill(SKCanvas c)
    {
        var l = Layout;
        DrawTable(c, _toys, Look, l.Width, l.Height);
        if (_engine is { } e)
        {
            BoardArt.Draw(c, _toys, Look, l, e.Setup.Width, e.Setup.Height, e.Setup.Wrap, e.Setup.Obstacles);
        }
    }

    /// <summary>The table top behind every screen.</summary>
    public static void DrawTable(SKCanvas c, ToyBox toys, Look look, float width, float height)
    {
        var area = new SKRect(0, 0, width, height);
        var table = SKColor.Parse(look.Table);
        if (look.GrainStrength <= 0)
        {
            c.DrawRect(area, toys.Fill(table));
            return;
        }

        toys.Wood(c, area, table, SKColor.Parse(look.Grain), 5, 0.2f * look.GrainStrength, 10);
    }

    public void DrawBoard(SKCanvas c)
    {
        if (_engine is not { } e)
        {
            return;
        }

        var l = Layout;
        DrawHud(c, e, l);
        c.Save();
        BoardArt.Enter(c, l, e.Setup.Width);
        float w = e.Setup.Width * l.Cell, h = e.Setup.Height * l.Cell;
        c.Save();
        c.ClipRect(e.Setup.Wrap ? new SKRect(-5, -5, w + 5, h + 5) : new SKRect(0, 0, w, h));
        if (Look.Lcd)
        {
            DrawLcd(c, e, l.Cell);
        }
        else
        {
            DrawItems(c, e, l.Cell);
            DrawGhost(c, e, l.Cell);
            DrawSnake(c, e, l.Cell);
        }

        c.Restore();
        c.Restore();
        DrawPops(c, l, e.Setup.Width);
    }

    private void DrawHud(SKCanvas c, GameEngine e, GameLayout l)
    {
        var ink = SKColor.Parse(Look.Text);
        var quiet = SKColor.Parse(Look.Muted);
        float x = l.HudX + 20, right = l.HudX + l.HudWidth - 84;
        string score = e.Score.ToString("N0");
        _toys.Text(c, score, x, 28, 34, ink, SKTextAlign.Left);
        float next = x + ToyBox.Measure(score, 34) + 16;

        if (e.Setup.Bank)
        {
            string pot = $"Pot {e.Pot:N0}";
            _toys.Text(c, pot, next, 29, 24, Look.Lcd ? ink : SKColor.Parse(Look.IsLight ? "#A3301F" : "#FFC9A8"), SKTextAlign.Left);
            next += ToyBox.Measure(pot, 24) + 14;
        }

        if (e.Combo > 1)
        {
            string combo = $"x{e.Combo}";
            _toys.Text(c, combo, next, 29, 24, Look.Lcd ? ink : SKColor.Parse(Look.IsLight ? "#A3301F" : "#FFC9A8"), SKTextAlign.Left);
            next += ToyBox.Measure(combo, 24) + 14;
            int left = (int)Math.Ceiling(e.ComboWindowLeftMs * 5.0 / GameEngine.ComboWindowMs);
            Row(c, next, 29, 5, 13, 16, left, SKColor.Parse("#D8362A"), SKColor.Parse("#D8362A"));
            next += 5 * 13 + 8;
        }

        if (e.ActivePower is { } power)
        {
            _toys.Text(c, PowerName(power.Kind), right, 20, 15, ink, SKTextAlign.Right);
            Row(c, right - 65, 41, 5, 13, 12, (int)Math.Ceiling(power.RemainingMs * 5.0 / power.TotalMs), SKColor.Parse("#2F7FC1"), SKColor.Parse("#2F7FC1"));
        }
        else if (e.Critter is { } critter)
        {
            _toys.Text(c, $"Critter {critter.TicksLeft}", right, 29, 16, ink, SKTextAlign.Right);
        }
        else if ((Best > 0 || Ghost is not null) && e.Setup.GoalFruits == 0)
        {
            int ahead = Ghost is { } g ? e.Score - g.Run.Score : 0;
            string best = Ghost is null ? $"Best {Best:N0}" : ahead > 0 ? $"{ahead:N0} ahead" : ahead < 0 ? $"{-ahead:N0} behind" : "Level";
            if (right - ToyBox.Measure(best, 16) > next)
            {
                _toys.Text(c, best, right, 29, 16, quiet, SKTextAlign.Right);
            }
        }

        // The goal, as a snake that fills up from the tail: fruit eaten on a level, or your best score elsewhere.
        int beads = e.Setup.GoalFruits > 0 ? e.Setup.GoalFruits : 15;
        int full = e.Setup.GoalFruits > 0 ? e.FoodsEaten : Best > 0 ? (int)Math.Min(15, e.Score * 15L / Best) : 0;
        if (e.Setup.GoalFruits > 0 || Best > 0)
        {
            float step = Math.Min(26, (l.HudWidth - 104) / beads);
            Row(c, l.HudX + 20, 58, beads, step, Math.Min(20, step * 1.2f), full, SKColor.Parse(Look.Paint), SKColor.Parse(Look.PaintAccent));
        }
    }

    private void Row(SKCanvas c, float x, float y, int count, float step, float width, int full, SKColor main, SKColor accent) =>
        BeadRow(c, _toys, Look, x, y, count, step, width, full, main, accent);

    /// <summary>A string of beads used for every kind of progress in the game.</summary>
    public static void BeadRow(SKCanvas c, ToyBox toys, Look look, float x, float y, int count, float step, float width, float full, SKColor main, SKColor accent)
    {
        if (look.Lcd)
        {
            var ink = SKColor.Parse(look.Text);
            float size = Math.Min(step - 3, width * 0.7f);
            for (int i = 0; i < count; i++)
            {
                float cx = x + step * (i + 0.5f);
                var box = new SKRect(cx - size / 2, y - size / 2, cx + size / 2, y + size / 2);
                if (i < full) c.DrawRect(box, toys.Fill(ink)); else { box.Inflate(-0.75f, -0.75f); c.DrawRect(box, toys.Line(ink.WithAlpha(120), 1.5f)); }
            }

            return;
        }

        c.DrawLine(x, y, x + step * count, y, toys.Line(SKColor.Parse("#7A4D27"), 3));
        var empty = look.IsLight ? ToyBox.Mix(SKColor.Parse(look.Table), SKColor.Parse(look.Peg == "#FFFFFF" ? "#7FA9AE" : look.Peg), 0.25f)
            : ToyBox.Mix(SKColor.Parse(look.Table), SKColors.Black, 0.25f);
        for (int i = 0; i < count; i++)
        {
            bool on = i < full;
            toys.Bead(c, x + step * (i + 0.5f), y, 0, on ? ((count - 1 - i) % 4 == 3 ? accent : main) : empty, width, step * 0.78f);
        }
    }

    private void DrawItems(SKCanvas c, GameEngine e, float cell)
    {
        if (!e.IsWon)
        {
            float t = Math.Clamp(_fruitAge / 220, 0, 1);
            float scale = ReduceMotion ? 1 : Math.Min(1, t * 1.6f) * (1 + MathF.Sin(t * MathF.PI) * 0.18f);
            float fx = (e.Food.X + 0.5f) * cell, fy = (e.Food.Y + 0.5f) * cell + 1;
            c.Save();
            if (Layout.Landscape)
            {
                c.RotateDegrees(90, fx, fy); // The board is turned, but fruit stays upright.
            }

            _toys.Fruit(c, e.FoodsEaten, fx, fy, cell * 0.44f, scale);
            c.Restore();
        }

        if (e.Golden is { } g)
        {
            bool fading = e.GoldenRemainingMs < 1500 && !ReduceMotion && (int)(_clock / 150) % 2 == 0;
            if (!fading)
            {
                _toys.Shade(c, (g.X + 0.5f) * cell, (g.Y + 0.5f) * cell, cell * 0.5f);
                _toys.Star(c, (g.X + 0.5f) * cell, (g.Y + 0.5f) * cell, cell * 0.4f, SKColor.Parse("#F3B32A"));
            }
        }

        if (e.PowerUp is { } p && !(p.RemainingMs < 2500 && !ReduceMotion && (int)(_clock / 150) % 2 == 0))
        {
            DrawToken(c, p.Kind, (p.Position.X + 0.5f) * cell, (p.Position.Y + 0.5f) * cell, cell * 0.52f);
        }
    }

    /// <summary>A power up: a painted blue disc with a plain white sign on it.</summary>
    private void DrawToken(SKCanvas c, PowerUpKind kind, float x, float y, float r)
    {
        _toys.Shade(c, x, y, r);
        c.DrawCircle(x, y + r * 0.14f, r, _toys.Fill(SKColor.Parse("#174A75")));
        c.DrawCircle(x, y, r, _toys.Fill(SKColor.Parse("#2F7FC1")));
        DrawSign(c, kind, x, y, r * 0.55f, SKColors.White, r * 0.2f);
    }

    private void DrawSign(SKCanvas c, PowerUpKind kind, float x, float y, float r, SKColor color, float stroke)
    {
        if (Layout.Landscape)
        {
            c.Save();
            c.RotateDegrees(90, x, y);
        }

        using var path = new SKPath();
        switch (kind)
        {
            case PowerUpKind.SlowTime: // Hourglass.
                path.MoveTo(x - r, y - r); path.LineTo(x + r, y - r); path.LineTo(x - r, y + r); path.LineTo(x + r, y + r); path.Close();
                c.DrawPath(path, _toys.Fill(color));
                break;
            case PowerUpKind.Phase: // Ghost.
                path.MoveTo(x - r, y + r); path.LineTo(x - r, y);
                path.ArcTo(new SKRect(x - r, y - r, x + r, y + r), 180, 180, false);
                path.LineTo(x + r, y + r); path.LineTo(x + r / 3, y + r * 0.5f); path.LineTo(x - r / 3, y + r); path.Close();
                c.DrawPath(path, _toys.Fill(color));
                break;
            case PowerUpKind.Magnet:
                path.MoveTo(x - r * 0.75f, y - r); path.LineTo(x - r * 0.75f, y);
                path.ArcTo(new SKRect(x - r * 0.75f, y - r * 0.75f, x + r * 0.75f, y + r * 0.75f), 180, -180, false);
                path.LineTo(x + r * 0.75f, y - r);
                c.DrawPath(path, _toys.Line(color, stroke * 1.3f));
                break;
            case PowerUpKind.Double:
                _toys.Text(c, "x2", x, y, r * 1.7f, color);
                break;
            default: // Scissors.
                c.DrawLine(x - r * 0.7f, y - r, x + r * 0.45f, y + r * 0.5f, _toys.Line(color, stroke));
                c.DrawLine(x + r * 0.7f, y - r, x - r * 0.45f, y + r * 0.5f, _toys.Line(color, stroke));
                c.DrawCircle(x - r * 0.6f, y + r * 0.75f, r * 0.3f, _toys.Line(color, stroke * 0.8f));
                c.DrawCircle(x + r * 0.6f, y + r * 0.75f, r * 0.3f, _toys.Line(color, stroke * 0.8f));
                break;
        }

        if (Layout.Landscape)
        {
            c.Restore();
        }
    }

    private void DrawSnake(SKCanvas c, GameEngine e, float cell)
    {
        int cols = e.Setup.Width, rows = e.Setup.Height;
        if (!_scattered)
        {
            float slide = !e.IsOver && e.PredictNextCell(out _) is not null ? Math.Clamp(Slide, 0, 1) : 0;
            _path.Build(e.Snake, e.NextHeading, slide, cols, rows);
            Lay(_path, Math.Min(_length, _path.Length), _swallows, _beads, SKColor.Parse(Look.Paint), SKColor.Parse(Look.PaintAccent));
        }

        var head = _path.Head;
        float alpha = e.ActivePower?.Kind == PowerUpKind.Phase ? 0.55f : 1;
        var (lx, ly, near) = Toward(head, e.Food, cols, rows, e.Setup.Wrap);
        bool alive = !e.IsOver;
        var pose = new HeadPose(e.IsDead ? Mood.Hurt : e.IsWon ? Mood.Happy : Mood.Calm, lx, ly,
            alive && near < 2.2f ? Math.Clamp((2.4f - near) / 1.2f, 0.05f, 1) : 0,
            alive && !ReduceMotion && near > 4 && _clock % 2300 > 1950 ? 0.7f : 0,
            !ReduceMotion && _clock % 3700 < 110);
        var (dx, dy) = e.NextHeading.Delta();
        float angle = Slide is > 0.02f and < 0.98f && !e.IsOver ? Angle(_path, dx, dy) : MathF.Atan2(dy, dx);
        DrawBody(c, _toys, _beads, _scattered ? null : _path, head, angle, SKColor.Parse(Look.Paint), pose, cell, cols, rows, e.Setup.Wrap, alpha, _tiles);
    }

    /// <summary>See through and without a shadow of its own, so it never looks like something to avoid.</summary>
    private void DrawGhost(SKCanvas c, GameEngine e, float cell)
    {
        if (Ghost?.Run is not { IsOver: false } g)
        {
            return;
        }

        int cols = g.Setup.Width, rows = g.Setup.Height;
        float slide = g.PredictNextCell(out _) is not null ? Ghost.Slide : 0;
        _ghostPath.Build(g.Snake, g.NextHeading, slide, cols, rows);
        var pale = SKColor.Parse(Look.IsLight ? "#8C8172" : "#D8D2C4");
        Lay(_ghostPath, Math.Min(g.Snake.Count - 1, _ghostPath.Length), [], _ghostBeads, pale, pale);
        var (dx, dy) = g.NextHeading.Delta();
        DrawBody(c, _toys, _ghostBeads, _ghostPath, _ghostPath.Head, MathF.Atan2(dy, dx), pale, new HeadPose(Mood.Calm, dx, dy), cell, cols, rows, e.Setup.Wrap, 0.3f, _tiles);
    }

    /// <summary>The head turns smoothly into a corner instead of snapping.</summary>
    private float Angle(BodyPath path, int dx, int dy)
    {
        float want = MathF.Atan2(dy, dx), from = path.Sample(0.3f).Angle;
        float delta = MathF.IEEERemainder(want - from, MathF.PI * 2);
        return want - delta * Math.Clamp(1 - Slide * 1.6f, 0, 1) * 0.6f;
    }

    /// <summary>The shortest way to a square, going around the edge when that is closer.</summary>
    private static (float X, float Y, float Distance) Toward((float X, float Y) from, GridPoint to, int cols, int rows, bool wrap)
    {
        float dx = to.X - from.X, dy = to.Y - from.Y;
        if (wrap)
        {
            dx = MathF.IEEERemainder(dx, cols);
            dy = MathF.IEEERemainder(dy, rows);
        }

        float d = MathF.Sqrt(dx * dx + dy * dy);
        return d < 0.01f ? (1, 0, 0) : (dx / d, dy / d, d);
    }

    /// <summary>Places beads along a body path. Every fourth bead takes the accent paint.</summary>
    public static void Lay(BodyPath path, float length, IReadOnlyList<float> swallows, List<Bead> beads, SKColor main, SKColor accent, Func<int, bool>? isAccent = null)
    {
        beads.Clear();
        int i = 0;
        for (float s = FirstBead; s <= length + 0.01f; s += BeadGap, i++)
        {
            var (x, y, angle) = path.Sample(s);
            float k = Math.Min(1, 0.42f + (length - s) * 0.22f);
            for (int j = 0; j < swallows.Count; j++)
            {
                float away = Math.Abs(swallows[j] - s);
                if (away < 1)
                {
                    k *= 1 + 0.24f * (1 - away);
                }
            }

            beads.Add(new Bead(x, y, angle, k, (isAccent?.Invoke(i) ?? i % 4 == 3) ? accent : main, 0, 0, 0));
        }
    }

    /// <summary>Draws a snake, repeating it on the far side wherever it crosses the edge of a board that wraps.</summary>
    public static void DrawBody(SKCanvas c, ToyBox toys, List<Bead> beads, BodyPath? thread, (float X, float Y) head, float angle, SKColor headColor,
        HeadPose pose, float cell, int cols, int rows, bool wrap, float alpha, HashSet<(int U, int V)> tiles)
    {
        tiles.Clear();
        if (wrap)
        {
            void Touch(float x, float y)
            {
                int u0 = (int)MathF.Floor((x - 0.2f) / cols), u1 = (int)MathF.Floor((x + 1.2f) / cols);
                int v0 = (int)MathF.Floor((y - 0.2f) / rows), v1 = (int)MathF.Floor((y + 1.2f) / rows);
                tiles.Add((u0, v0)); tiles.Add((u1, v0)); tiles.Add((u0, v1)); tiles.Add((u1, v1));
            }

            Touch(head.X, head.Y);
            foreach (var b in beads)
            {
                Touch(b.X, b.Y);
            }
        }
        else
        {
            tiles.Add((0, 0));
        }

        if (alpha < 1)
        {
            using var see = new SKPaint { Color = SKColors.White.WithAlpha((byte)(255 * alpha)) };
            c.SaveLayer(see);
        }

        foreach (var (u, v) in tiles)
        {
            c.Save();
            c.Translate((0.5f - u * cols) * cell, (0.5f - v * rows) * cell);
            foreach (var b in beads)
            {
                toys.Shade(c, b.X * cell, b.Y * cell, cell * 0.5f * b.Size, 0.15f);
            }

            if (thread is not null)
            {
                using var line = new SKPath();
                line.MoveTo(head.X * cell, head.Y * cell);
                foreach (var b in beads)
                {
                    line.LineTo(b.X * cell, b.Y * cell);
                }

                toys.Thread(c, line, cell * 0.2f);
            }

            for (int i = beads.Count - 1; i >= 0; i--)
            {
                var b = beads[i];
                toys.Bead(c, b.X * cell, b.Y * cell, b.Angle, b.Color, cell * 0.86f * b.Size, cell * 0.66f * Math.Min(1, b.Size));
            }

            toys.Shade(c, head.X * cell, head.Y * cell, cell * 0.66f, 0.18f);
            toys.Head(c, head.X * cell, head.Y * cell, angle, cell * 1.36f, headColor, pose);
            c.Restore();
        }

        if (alpha < 1)
        {
            c.Restore();
        }
    }

    /// <summary>The 1997 screen: square dots that move one step at a time.</summary>
    private void DrawLcd(SKCanvas c, GameEngine e, float cell)
    {
        var ink = SKColor.Parse(Look.Text);
        var back = SKColor.Parse(Look.BoardA);
        void Dot(float x, float y, float w, float h, SKColor color) => c.DrawRect(x, y, w, h, _toys.Fill(color));
        float s = cell * 0.28f, fx = e.Food.X * cell, fy = e.Food.Y * cell, mid = (cell - s) / 2;
        if (!e.IsWon)
        {
            Dot(fx + mid, fy + 1, s, s, ink); Dot(fx + 1, fy + mid, s, s, ink);
            Dot(fx + cell - s - 1, fy + mid, s, s, ink); Dot(fx + mid, fy + cell - s - 1, s, s, ink);
        }

        if (e.Golden is { } g)
        {
            float gx = (g.X + 0.5f) * cell, gy = (g.Y + 0.5f) * cell, r = cell * 0.45f;
            using var star = new SKPath();
            star.MoveTo(gx, gy - r); star.LineTo(gx + r, gy); star.LineTo(gx, gy + r); star.LineTo(gx - r, gy); star.Close();
            c.DrawPath(star, _toys.Fill(ink));
        }

        if (e.PowerUp is { } p)
        {
            DrawSign(c, p.Kind, (p.Position.X + 0.5f) * cell, (p.Position.Y + 0.5f) * cell, cell * 0.42f, ink, cell * 0.12f);
        }

        if (e.Critter is { } critter)
        {
            foreach (var (part, flip) in new[] { (critter.Left, false), (critter.Right, true) })
            {
                float x = part.X * cell, y = part.Y * cell;
                Dot(flip ? x : x + cell * 0.2f, y + cell * 0.3f, cell * 0.8f, cell * 0.42f, ink);
                if (critter.Shape % 2 == 0) Dot(x + cell * (flip ? 0.55f : 0.3f), y + 1, cell * 0.16f, cell * 0.25f, ink);
                if (critter.Shape % 3 == 0) Dot(x + cell * 0.42f, y + cell * 0.76f, cell * 0.16f, cell * 0.2f, ink);
            }
        }

        if (e.IsDead && !ReduceMotion && (int)(_clock / 140) % 2 == 0)
        {
            return; // The snake blinks when it is hit, like it did then.
        }

        if (Ghost?.Run is { IsOver: false } ghost)
        {
            foreach (var b in ghost.Snake)
            {
                Dot(b.X * cell + 0.75f, b.Y * cell + 0.75f, cell - 1.5f, cell - 1.5f, ink.WithAlpha(60));
            }
        }

        var phase = e.ActivePower?.Kind == PowerUpKind.Phase;
        foreach (var b in e.Snake)
        {
            Dot(b.X * cell + 0.75f, b.Y * cell + 0.75f, cell - 1.5f, cell - 1.5f, phase ? ink.WithAlpha(140) : ink);
        }

        var (dx, dy) = e.NextHeading.Delta();
        float eye = Math.Max(2, cell * 0.24f), ex = (e.Head.X + 0.5f + dx * 0.18f - dy * 0.2f) * cell, ey = (e.Head.Y + 0.5f + dy * 0.18f - Math.Abs(dx) * 0.2f) * cell;
        Dot(ex - eye / 2, ey - eye / 2, eye, eye, back);
    }

    private void DrawPops(SKCanvas c, GameLayout l, int cols)
    {
        var ink = SKColor.Parse(Look.Name == "Beach" ? "#173640" : Look.Text);
        foreach (var p in _pops)
        {
            var (gx, gy) = l.Landscape ? (p.Y + 0.5f, cols - p.X - 0.5f) : (p.X + 0.5f, p.Y + 0.5f);
            float half = ToyBox.Measure(p.Text, 20) / 2 + 6;
            float x = Math.Clamp(l.BoardX + gx * l.Cell, l.BoardX + half, l.BoardX + l.BoardWidth - half);
            float y = Math.Max(l.BoardY + 14, l.BoardY + gy * l.Cell - l.Cell * 0.9f - (ReduceMotion ? 0 : p.Age / 40));
            float fade = 1 - Math.Max(0, p.Age - 450) / 300;
            _toys.Text(c, p.Text, x, y, 20, ink.WithAlpha((byte)(255 * Math.Clamp(fade, 0, 1))));
        }
    }

    /// <summary>The steering area under the board: the round pad, or a short hint when swiping.</summary>
    public void DrawPad(SKCanvas c) => DrawPad(c, _toys, Look, Layout, Held, Hint);

    public static void DrawPad(SKCanvas c, ToyBox toys, Look look, GameLayout l, Direction? held, string hint)
    {
        var quiet = SKColor.Parse(look.Muted);
        if (!l.HasPad)
        {
            Lines(c, toys, hint, l.ZoneX + l.ZoneWidth / 2, l.ZoneY + l.ZoneHeight / 2, quiet);
            return;
        }

        float x = l.PadX, y = l.PadY, r = l.PadRadius;
        var face = SKColor.Parse(look.Surface);
        var accent = SKColor.Parse(look.Accent);
        if (!look.Lcd)
        {
            toys.Shade(c, x, y + 4, r * 1.05f, 0.3f);
        }

        c.DrawCircle(x, y + (look.Lcd ? 3 : 7), r, toys.Fill(SKColor.Parse(look.Edge)));
        c.Save();
        if (held is { } pressed)
        {
            var (dx, dy) = pressed.Delta();
            c.Translate(dx * 3, dy * 3 + 1);
        }

        using (var disc = new SKPath())
        {
            disc.AddCircle(x, y, r);
            c.Save();
            c.ClipPath(disc, antialias: true);
            if (look.Lcd) c.DrawCircle(x, y, r, toys.Fill(face));
            else toys.Wood(c, new SKRect(x - r, y - r, x + r, y + r), face, SKColor.Parse(look.Grain), 3, 0.22f, 7);
            if (held is { } h)
            {
                using var wedge = new SKPath();
                wedge.MoveTo(x, y);
                wedge.ArcTo(new SKRect(x - r, y - r, x + r, y + r), -135 + (int)h * 90, 90, false);
                wedge.Close();
                c.DrawPath(wedge, toys.Fill(accent.WithAlpha(0x33)));
            }

            for (int i = 0; i < 4; i++)
            {
                float a = MathF.PI / 4 + i * MathF.PI / 2, cos = MathF.Cos(a), sin = MathF.Sin(a);
                c.DrawLine(x + cos * r * 0.3f, y + sin * r * 0.3f, x + cos * r * 0.97f, y + sin * r * 0.97f, toys.Line(SKColor.Parse(look.Edge).WithAlpha(0x88), 2));
            }

            c.Restore();
        }

        using (var arrow = new SKPath())
        {
            float k = r / 100;
            arrow.MoveTo(0, -9 * k); arrow.LineTo(12 * k, 8 * k); arrow.LineTo(-12 * k, 8 * k); arrow.Close();
            for (int i = 0; i < 4; i++)
            {
                c.Save();
                c.Translate(x, y);
                c.RotateDegrees(i * 90);
                c.Translate(0, -r * 0.62f);
                var color = held is { } h && (int)h == i ? accent : quiet;
                c.DrawPath(arrow, toys.Line(color, 7 * k));
                c.DrawPath(arrow, toys.Fill(color));
                c.Restore();
            }
        }

        c.DrawCircle(x, y, r * 0.2f, toys.Fill(SKColor.Parse(look.Edge).WithAlpha(0x66)));
        c.DrawCircle(x, y + 1.5f, r * 0.18f, toys.Fill(ToyBox.Mix(face, SKColor.Parse(look.Edge), 0.25f)));
        c.Restore();

        // The hint goes in the space the pad leaves free.
        float reach = r + 12;
        bool padOnRight = x > l.ZoneX + l.ZoneWidth / 2;
        float from = padOnRight ? l.ZoneX : x + reach, to = padOnRight ? x - reach : l.ZoneX + l.ZoneWidth;
        if (to - from > 90)
        {
            Lines(c, toys, hint, (from + to) / 2, y, quiet);
        }
    }

    private static void Lines(SKCanvas c, ToyBox toys, string text, float x, float y, SKColor color)
    {
        if (text.Length == 0)
        {
            return;
        }

        var lines = text.Split('\n');
        for (int i = 0; i < lines.Length; i++)
        {
            toys.Text(c, lines[i], x, y + (i - (lines.Length - 1) / 2f) * 23, 18, color);
        }
    }

    public void Dispose() => _toys.Dispose();

    public readonly record struct Bead(float X, float Y, float Angle, float Size, SKColor Color, float Vx, float Vy, float Vr);

    private readonly record struct Pop(int X, int Y, string Text, float Age);
}
