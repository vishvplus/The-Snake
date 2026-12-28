using SkiaSharp;
using TheSnake.Core;

namespace TheSnake.Rendering;

/// <summary>
/// The home screen map. The snake itself is the map: one numbered bead for every level cleared, its head on
/// the level to play next, and empty dips for the levels ahead. Other modes sit beside the trail as fruit.
/// </summary>
public sealed class TrailArt
{
    private readonly List<(SKPoint At, float Radius, int Level, TrailStop? Stop)> _spots = [];
    private readonly float[] _along = new float[201];
    /// <summary>Room for the head and its shadow when it sits on level 1.</summary>
    private float Foot => 1.72f * Bead(_height);

    private float _width;
    private float _height;

    /// <summary>What is under a finger: a level number, a stop, or nothing.</summary>
    public (int Level, TrailStop? Stop) Hit(float x, float y)
    {
        var best = _spots.Select(s => (s.Level, s.Stop, Gap: SKPoint.Distance(s.At, new SKPoint(x, y)) - s.Radius))
            .Where(s => s.Gap < 8).OrderBy(s => s.Gap).FirstOrDefault();
        return (best.Level, best.Stop);
    }

    /// <summary>The widest a bead may be on a map of this height.</summary>
    private static float Bead(float height) => Math.Min(58, height * 0.14f);

    private SKPoint Raw(float f) => new(_width / 2 + MathF.Sin(f * 7.4f + 2.9f) * _width * 0.33f, _height - Foot - f * (_height - Foot - 44));

    /// <summary>Evenly spaced points on the curve, so beads never bunch up at a bend.</summary>
    private SKPoint At(float slot, int slots)
    {
        if (slot < 0)
        {
            var a = At(0, slots);
            var b = At(0.3f, slots);
            return new SKPoint(a.X + (a.X - b.X) * -slot / 0.3f, a.Y + (a.Y - b.Y) * -slot / 0.3f);
        }

        float want = Math.Clamp(slot / (slots - 1), 0, 1) * _along[200];
        int j = Array.FindIndex(_along, v => v >= want - 0.0001f);
        j = Math.Max(1, j);
        float span = _along[j] - _along[j - 1];
        return Raw((j - 1 + (span <= 0 ? 0 : (want - _along[j - 1]) / span)) / 200);
    }

    public void Draw(SKCanvas c, ToyBox toys, Look look, float width, float height, int current, bool blink, bool tongue)
    {
        _spots.Clear();
        (_width, _height) = (width, height);
        if (width < 100 || height < 100)
        {
            return;
        }

        for (int j = 1; j <= 200; j++)
        {
            _along[j] = _along[j - 1] + SKPoint.Distance(Raw(j / 200f), Raw((j - 1) / 200f));
        }

        int slots = height < 330 ? 8 : 12;
        int headSlot = Math.Min(current - 1, slots - 5);
        int first = current - headSlot;
        float d = Math.Min(Bead(height), _along[200] / (slots - 1) * 0.74f);
        var ink = SKColor.Parse(look.Muted);
        var table = SKColor.Parse(look.Table);
        var main = SKColor.Parse(look.Paint);
        var accent = SKColor.Parse(look.PaintAccent);

        for (int i = slots - 1; i > headSlot; i--)
        {
            var p = At(i, slots);
            c.DrawCircle(p, d * 0.34f, toys.Fill(ToyBox.Mix(table, SKColors.Black, 0.28f)));
            c.DrawCircle(p.X, p.Y + 2.5f, d * 0.33f, toys.Fill(ToyBox.Mix(table, look.IsLight ? SKColor.Parse(look.Grain) : SKColors.White, look.IsLight ? 0.2f : 0.1f)));
            toys.Text(c, (first + i).ToString(), p.X, p.Y + 3, Math.Min(18, d * 0.4f), SKColor.Parse(look.Text));
            _spots.Add((p, d * 0.36f, first + i, null));
        }

        int fruit = 0;
        foreach (var stop in Progression.Stops)
        {
            int slot = stop.Level - first;
            if (slot > headSlot && slot < slots)
            {
                var p = At(slot, slots);
                float text = ToyBox.Measure(stop.Name, 17), fx = p.X + d * 0.86f, fy = p.Y - d * 0.62f;
                var color = SKColor.Parse(look.Text);
                if (fx + d * 0.44f + text < width - 12)
                {
                    toys.Text(c, stop.Name, fx + d * 0.44f, fy + 2, 17, color, SKTextAlign.Left);
                    _spots.Add((new SKPoint(fx + text / 2, fy), text / 2 + d * 0.3f, 0, stop));
                }
                else
                {
                    // Too close to the right edge: the name goes above the fruit instead.
                    (fx, fy) = (Math.Min(p.X + d * 1.5f, width - 12 - text / 2), p.Y - d * 0.62f);
                    toys.Text(c, stop.Name, fx, Math.Max(12, fy - d * 0.62f), 17, color);
                    _spots.Add((new SKPoint(fx, fy - d * 0.2f), d * 0.6f, 0, stop));
                }

                toys.Fruit(c, fruit, fx, fy, d * 0.32f);
            }

            fruit++;
        }

        float from = first > 1 ? -0.9f : 0;
        if (headSlot > 0 || first > 1)
        {
            for (int i = 0; i < headSlot; i++)
            {
                var p = At(i, slots);
                Shade(c, toys, look, p.X, p.Y, d * 0.72f);
            }

            using var thread = new SKPath();
            for (float f = from; f <= headSlot; f += 0.05f)
            {
                var p = At(f, slots);
                if (f == from) thread.MoveTo(p); else thread.LineTo(p);
            }

            if (look.Lcd) c.DrawPath(thread, toys.Line(main, 7)); else toys.Thread(c, thread, 7);
        }

        for (float f = from < 0 ? -0.5f : 0; f < headSlot; f += 0.5f)
        {
            bool spacer = MathF.Abs(f - MathF.Round(f)) > 0.25f;
            var p = At(f, slots);
            var q = At(f + 0.02f, slots);
            float angle = MathF.Atan2(q.Y - p.Y, q.X - p.X);
            bool tail = !spacer && f == 0 && first == 1;
            Bead(c, toys, look, p.X, p.Y, angle, spacer ? accent : main, d * (spacer ? 0.78f : tail ? 0.86f : 1), d * (spacer ? 0.34f : 0.84f));
            if (!spacer)
            {
                toys.Text(c, (first + (int)MathF.Round(f)).ToString(), p.X, p.Y + 1, d * 0.4f, OnPaint(main));
                _spots.Add((p, d * 0.5f, first + (int)MathF.Round(f), null));
            }
        }

        var head = At(headSlot, slots);
        var next = At(headSlot + 0.03f, slots);
        Shade(c, toys, look, head.X, head.Y, d * 1.05f);
        Head(c, toys, look, head.X, head.Y, MathF.Atan2(next.Y - head.Y, next.X - head.X), d * 1.75f, new HeadPose(Mood.Calm, 0.5f, 0.75f, Tongue: tongue ? 0.8f : 0, Blink: blink));
        _spots.Add((head, d * 0.9f, current, null));
    }

    /// <summary>White or dark numbers, whichever reads better on the paint.</summary>
    private static SKColor OnPaint(SKColor paint) => Look.Luminance(paint) > 0.32 ? SKColor.Parse("#35210F") : SKColors.White;

    internal static void Shade(SKCanvas c, ToyBox toys, Look look, float x, float y, float r)
    {
        if (!look.Lcd)
        {
            toys.Shade(c, x, y, r);
        }
    }

    internal static void Bead(SKCanvas c, ToyBox toys, Look look, float x, float y, float angle, SKColor color, float width, float length)
    {
        if (!look.Lcd)
        {
            toys.Bead(c, x, y, angle, color, width, length);
            return;
        }

        c.Save();
        c.Translate(x, y);
        c.RotateRadians(angle);
        c.DrawRect(-length / 2, -width / 2, length, width, toys.Fill(color));
        c.Restore();
    }

    internal static void Head(SKCanvas c, ToyBox toys, Look look, float x, float y, float angle, float size, HeadPose pose)
    {
        if (!look.Lcd)
        {
            toys.Head(c, x, y, angle, size, SKColor.Parse(look.Paint), pose);
            return;
        }

        float u = size * 0.42f;
        var ink = SKColor.Parse(look.Text);
        var back = SKColor.Parse(look.BoardA);
        c.DrawRect(x - u, y - u, u * 2, u * 2, toys.Fill(ink));
        foreach (float side in (float[])[-0.45f, 0.45f])
        {
            float ex = x + side * u, ey = y - u * 0.2f, r = u * 0.2f;
            if (pose.Mood == Mood.Hurt)
            {
                c.DrawLine(ex - r, ey - r, ex + r, ey + r, toys.Line(back, u * 0.12f));
                c.DrawLine(ex + r, ey - r, ex - r, ey + r, toys.Line(back, u * 0.12f));
            }
            else
            {
                float h = pose.Blink || pose.Mood == Mood.Happy ? r * 0.35f : r;
                c.DrawRect(ex - r, ey - h, r * 2, h * 2, toys.Fill(back));
            }
        }

        if (pose.Mood == Mood.Happy)
        {
            c.DrawRect(x - u * 0.4f, y + u * 0.4f, u * 0.8f, u * 0.14f, toys.Fill(back));
        }
    }
}

/// <summary>The picture on the result screen: a coiled happy snake with stars, or a snake in pieces.</summary>
public static class ResultArt
{
    /// <param name="stars">0 to 3, or -1 for modes without stars.</param>
    public static void Draw(SKCanvas c, ToyBox toys, Look look, float width, float height, bool happy, int stars, float progress)
    {
        bool withStars = happy && stars >= 0;
        float u = Math.Min(Math.Min(150, width * 0.34f), height / (withStars ? 3.12f : 2.75f));
        if (u < 20)
        {
            return;
        }

        float ease = 1 - MathF.Pow(1 - Math.Clamp(progress, 0, 1), 3);
        float cx = width / 2, cy = withStars ? height - u * 1.42f : height / 2 - (happy ? u * 0.12f : 0);
        var main = SKColor.Parse(look.Paint);
        var accent = SKColor.Parse(look.PaintAccent);
        if (happy)
        {
            (float X, float Y, float A) At(float i)
            {
                float a = 0.35f + i * 0.42f;
                return (cx + MathF.Cos(a) * u * 1.02f, cy + u * 0.18f + MathF.Sin(a) * u * 0.92f, a + MathF.PI / 2);
            }

            using var thread = new SKPath();
            for (float i = 0; i <= 12; i += 0.2f)
            {
                var p = At(i);
                if (i == 0) thread.MoveTo(p.X, p.Y); else thread.LineTo(p.X, p.Y);
            }

            for (int i = 0; i < 13; i++)
            {
                TrailArt.Shade(c, toys, look, At(i).X, At(i).Y, u * 0.3f);
            }

            if (look.Lcd) c.DrawPath(thread, toys.Line(main, u * 0.12f)); else toys.Thread(c, thread, u * 0.12f);
            for (int i = 0; i < 13; i++)
            {
                var p = At(i);
                TrailArt.Bead(c, toys, look, p.X, p.Y, p.A, i % 4 == 3 ? accent : main, u * 0.5f * Math.Min(1, 0.5f + i * 0.12f), u * 0.36f);
            }

            TrailArt.Shade(c, toys, look, cx, cy + u * 0.1f, u * 0.62f);
            TrailArt.Head(c, toys, look, cx, cy + u * 0.1f, look.Lcd ? 0 : -MathF.PI / 2, u * 1.05f, new HeadPose(Mood.Happy, Tongue: 0.6f));
            for (int i = 0; withStars && i < 3; i++)
            {
                bool on = i < stars;
                var color = on ? (look.Lcd ? main : SKColor.Parse("#F3B32A")) : ToyBox.Mix(SKColor.Parse(look.Table), look.IsLight ? SKColor.Parse(look.Grain) : SKColors.White, 0.25f);
                toys.Star(c, cx + (i - 1) * u * 0.62f, cy - u * 1.27f + (i == 1 ? -8 : 8), u * 0.24f * (on ? Math.Max(0.05f, ease) : 1), color);
            }

            return;
        }

        var random = new SeedRandom(11);
        float Next() => random.Next(10_000) / 10_000f;
        for (int i = 0; i < 11; i++)
        {
            float a = i / 11f * MathF.PI * 2 + Next() * 0.4f, d = u * (0.86f + Next() * 0.36f) * (0.4f + 0.6f * ease);
            float x = cx + MathF.Cos(a) * d * 1.12f, y = cy + MathF.Sin(a) * d * 0.86f;
            TrailArt.Shade(c, toys, look, x, y, u * 0.27f);
            TrailArt.Bead(c, toys, look, x, y, Next() * 6.28f, i % 4 == 3 ? accent : main, u * 0.44f, u * 0.33f);
        }

        TrailArt.Shade(c, toys, look, cx, cy, u * 0.66f);
        TrailArt.Head(c, toys, look, cx, cy, look.Lcd ? 0 : -MathF.PI / 2 + 0.28f, u * 1.12f, new HeadPose(Mood.Hurt, Tongue: 0.35f));
    }
}
