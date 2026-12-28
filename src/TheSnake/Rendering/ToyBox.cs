using SkiaSharp;
using TheSnake.Core;

namespace TheSnake.Rendering;

public enum Mood
{
    Calm,
    Hurt,
    Happy,
}

public readonly record struct HeadPose(Mood Mood = Mood.Calm, float LookX = 1, float LookY = 0, float Mouth = 0, float Tongue = 0, bool Blink = false);

/// <summary>
/// Draws every wooden thing in the game: beads, the head, fruit, pegs, stars and grain. All shading is made
/// in code, so there are no image files and it stays sharp at any size. Beads, fruit and shadows are painted
/// once and reused, which keeps each frame cheap. Sizes are in dp; <paramref name="density"/> is the screen's.
/// </summary>
public sealed class ToyBox(float density) : IDisposable
{
    private static readonly SKColor Shadow = new(40, 20, 5);
    private static readonly SKColor Deep = SKColor.Parse("#1A0D04");
    private static readonly SKColor Pale = SKColor.Parse("#FFF6DA");
    private static readonly SKColor Ink = SKColor.Parse("#2A1405");
    private static readonly SKColor EyeWhite = SKColor.Parse("#FFFAF0");
    private static readonly SKColor String = SKColor.Parse("#5A3417");
    private static readonly SKColor Tongue = SKColor.Parse("#D8402F");
    private static readonly SKSamplingOptions Smooth = new(SKFilterMode.Linear, SKMipmapMode.None);
    private static readonly string[] FruitColors = ["#D8362A", "#E88A1C", "#8CAB2F", "#7A3F8F"];

    private readonly Dictionary<(int Kind, uint Color, int W, int L), SKImage> _sprites = [];
    private readonly SKPaint _fill = new() { IsAntialias = true };
    private readonly SKPaint _stroke = new() { IsAntialias = true, IsStroke = true, StrokeCap = SKStrokeCap.Round, StrokeJoin = SKStrokeJoin.Round };
    private readonly SKPaint _image = new() { IsAntialias = true };

    public static SKTypeface Typeface { get; set; } = SKTypeface.Default;

    public float Density { get; } = density;

    public static SKColor Mix(SKColor a, SKColor b, float t) => new(
        (byte)(a.Red + (b.Red - a.Red) * t),
        (byte)(a.Green + (b.Green - a.Green) * t),
        (byte)(a.Blue + (b.Blue - a.Blue) * t));

    public static SKColor Light(SKColor c, float t) => Mix(c, Pale, t);

    public static SKColor Dark(SKColor c, float t) => Mix(c, Deep, t);

    public SKPaint Fill(SKColor color)
    {
        _fill.Shader = null;
        _fill.Color = color;
        return _fill;
    }

    public SKPaint Line(SKColor color, float width)
    {
        _stroke.Shader = null;
        _stroke.Color = color;
        _stroke.StrokeWidth = width;
        return _stroke;
    }

    /// <summary>A plank with wavy grain. Slow, so draw it once into a still layer.</summary>
    public void Wood(SKCanvas c, SKRect area, SKColor color, SKColor grain, int seed, float strength = 0.16f, float step = 9)
    {
        c.Save();
        c.ClipRect(area);
        c.DrawRect(area, Fill(color));
        var random = new SeedRandom((ulong)seed);
        float Next() => random.Next(10_000) / 10_000f;
        using var path = new SKPath();
        for (float y = -10; y < area.Height + 20; y += step * (0.5f + Next()))
        {
            float alpha = strength * (0.3f + Next() * 0.7f), width = 0.6f + Next() * 1.6f, phase = Next() * 6, wave = 2 + Next() * 5;
            path.Reset();
            for (float x = 0; x <= area.Width + 16; x += 16)
            {
                float yy = area.Top + y + MathF.Sin(x / 90 + phase) * wave + MathF.Sin(x / 31 + phase * 2) * wave * 0.25f;
                if (x == 0) path.MoveTo(area.Left, yy); else path.LineTo(area.Left + x, yy);
            }

            c.DrawPath(path, Line(grain.WithAlpha((byte)(255 * Math.Clamp(alpha, 0, 1))), width));
        }

        c.Restore();
    }

    /// <summary>A soft round shadow on the table.</summary>
    public void Shade(SKCanvas c, float x, float y, float r, float strength = 0.22f)
    {
        var sprite = Sprite((0, 0, 48, 48), 96, 96, 1, s =>
        {
            using var paint = new SKPaint { Shader = SKShader.CreateRadialGradient(new(48, 48), 48, [Shadow, Shadow, Shadow.WithAlpha(0)], [0, 0.26f, 1], SKShaderTileMode.Clamp) };
            s.DrawRect(0, 0, 96, 96, paint);
        });
        float cx = x + r * 0.16f, cy = y + r * 0.3f, half = r * 1.15f;
        _image.Color = SKColors.White.WithAlpha((byte)(255 * Math.Clamp(strength * 1.6f, 0, 1)));
        c.DrawImage(sprite, new SKRect(cx - half, cy - half, cx + half, cy + half), Smooth, _image);
    }

    /// <summary>One turned bead. Width is across the string, length is along it.</summary>
    public void Bead(SKCanvas c, float x, float y, float angle, SKColor color, float width, float length, float alpha = 1)
    {
        // Sizes snap to half a dp so a growing bead reuses a few sprites.
        int w = Math.Max(2, (int)MathF.Round(width * 2)), l = Math.Max(2, (int)MathF.Round(length * 2));
        var sprite = Sprite((1, (uint)color, w, l), l / 2f + 4, w / 2f + 4, Density, s => PaintBead(s, color, w / 2f, l / 2f));
        c.Save();
        c.Translate(x, y);
        c.RotateRadians(angle);
        float cos = MathF.Cos(angle);
        if (cos < -0.01f || (MathF.Abs(cos) <= 0.01f && MathF.Sin(angle) > 0))
        {
            c.Scale(1, -1); // Keep the light on the upper left whichever way the bead points.
        }

        _image.Color = SKColors.White.WithAlpha((byte)(255 * alpha));
        c.DrawImage(sprite, new SKRect(-length / 2 - 2, -width / 2 - 2, length / 2 + 2, width / 2 + 2), Smooth, _image);
        c.Restore();
    }

    private static void PaintBead(SKCanvas c, SKColor color, float w, float l)
    {
        c.Translate(2, 2);
        using var paint = new SKPaint { IsAntialias = true };
        using var shape = new SKRoundRect(new SKRect(0, 0, l, w), l * 0.36f);
        paint.Shader = SKShader.CreateLinearGradient(new(0, 0), new(0, w),
            [Dark(color, 0.42f), color, Light(color, 0.5f), color, Dark(color, 0.5f)], [0, 0.16f, 0.38f, 0.6f, 1], SKShaderTileMode.Clamp);
        c.DrawRoundRect(shape, paint);
        c.ClipRoundRect(shape, antialias: true);
        paint.Shader = SKShader.CreateLinearGradient(new(0, 0), new(l, 0),
            [Deep.WithAlpha(0x55), Deep.WithAlpha(0), Deep.WithAlpha(0), Deep.WithAlpha(0x55)], [0, 0.25f, 0.75f, 1], SKShaderTileMode.Clamp);
        c.DrawRect(0, 0, l, w, paint);
        paint.Shader = null;
        paint.IsStroke = true;
        paint.StrokeWidth = 0.8f;
        paint.Color = Deep.WithAlpha(33);
        using var path = new SKPath();
        for (int i = 1; i < 4; i++)
        {
            path.MoveTo(l * i / 4, 0);
            path.QuadTo(l * i / 4 + l * 0.09f, w / 2, l * i / 4, w);
        }

        c.DrawPath(path, paint);
        paint.IsStroke = false;
        paint.Color = SKColor.Parse("#FFFBE8").WithAlpha(128);
        c.DrawOval(l * 0.5f, w * 0.27f, l * 0.26f, w * 0.055f, paint);
    }

    /// <summary>The string that holds the beads together.</summary>
    public void Thread(SKCanvas c, SKPath path, float width) => c.DrawPath(path, Line(String, width));

    public void Head(SKCanvas c, float x, float y, float angle, float size, SKColor color, HeadPose pose)
    {
        float u = size / 2;
        c.Save();
        c.Translate(x, y);
        c.RotateRadians(angle);

        if (pose.Tongue > 0)
        {
            float t = u * (1.05f + pose.Tongue * 0.55f);
            var line = Line(Tongue, u * 0.13f);
            c.DrawLine(u * 0.7f, 0, t, 0, line);
            c.DrawLine(t, 0, t + u * 0.2f, -u * 0.17f, line);
            c.DrawLine(t, 0, t + u * 0.2f, u * 0.17f, line);
        }

        using var shape = new SKPath();
        shape.MoveTo(-u * 0.92f, -u * 0.42f);
        shape.CubicTo(-u * 0.8f, -u, u * 0.1f, -u * 1.12f, u * 0.62f, -u * 0.72f);
        shape.CubicTo(u * 1.12f, -u * 0.46f, u * 1.12f, u * 0.46f, u * 0.62f, u * 0.72f);
        shape.CubicTo(u * 0.1f, u * 1.12f, -u * 0.8f, u, -u * 0.92f, u * 0.42f);
        shape.QuadTo(-u * 1.02f, 0, -u * 0.92f, -u * 0.42f);
        shape.Close();
        using (var shader = SKShader.CreateRadialGradient(new(-u * 0.05f, -u * 0.05f), u * 1.15f,
                   [Light(color, 0.42f), color, Dark(color, 0.45f)], [0.08f, 0.55f, 1], SKShaderTileMode.Clamp))
        {
            var fill = Fill(color);
            fill.Color = SKColors.Black;
            fill.Shader = shader;
            c.DrawPath(shape, fill);
            fill.Shader = null;
        }

        c.Save();
        c.ClipPath(shape, antialias: true);
        using (var grain = new SKPath())
        {
            for (int i = -3; i < 4; i++)
            {
                grain.MoveTo(-u, i * u * 0.26f);
                grain.QuadTo(0, i * u * 0.36f, u * 1.1f, i * u * 0.2f);
            }

            c.DrawPath(grain, Line(Deep.WithAlpha(26), u * 0.035f));
        }

        if (pose.Mouth > 0)
        {
            using var mouth = new SKPath();
            mouth.MoveTo(u * 1.2f, -u * 0.62f * pose.Mouth);
            mouth.QuadTo(u * (1 - 0.75f * pose.Mouth), 0, u * 1.2f, u * 0.62f * pose.Mouth);
            mouth.Close();
            c.DrawPath(mouth, Fill(SKColor.Parse("#5C1712")));
        }

        c.Restore();
        if (pose.Mouth <= 0)
        {
            c.DrawOval(u * 0.8f, -u * 0.17f, u * 0.05f, u * 0.035f, Fill(Dark(color, 0.6f)));
            c.DrawOval(u * 0.8f, u * 0.17f, u * 0.05f, u * 0.035f, Fill(Dark(color, 0.6f)));
        }

        // Where to look, turned into the head's own direction.
        float cos = MathF.Cos(-angle), sin = MathF.Sin(-angle);
        float lx = pose.LookX * cos - pose.LookY * sin, ly = pose.LookX * sin + pose.LookY * cos;
        for (int side = -1; side <= 1; side += 2)
        {
            float ex = u * 0.14f, ey = side * u * 0.5f, er = u * 0.34f;
            if (pose.Mood == Mood.Happy || pose.Blink)
            {
                float bx = pose.Mood == Mood.Happy ? ex - u * 0.12f : ex;
                c.DrawArc(new SKRect(bx - er * 0.7f, ey - er * 0.7f, bx + er * 0.7f, ey + er * 0.7f), -66, 132, false, Line(Ink, u * 0.11f));
                continue;
            }

            c.DrawCircle(ex + u * 0.02f, ey + u * 0.05f, er * 1.06f, Fill(Ink.WithAlpha(0x55)));
            c.DrawCircle(ex, ey, er, Fill(EyeWhite));
            if (pose.Mood == Mood.Hurt)
            {
                using var spiral = new SKPath();
                spiral.MoveTo(ex, ey);
                for (float t = 0.3f; t < 11; t += 0.3f)
                {
                    spiral.LineTo(ex + MathF.Cos(t + side) * er * 0.065f * t, ey + MathF.Sin(t + side) * er * 0.065f * t);
                }

                c.DrawPath(spiral, Line(Ink, u * 0.085f));
                continue;
            }

            float px = ex + lx * er * 0.38f, py = ey + ly * er * 0.38f;
            c.DrawCircle(px, py, er * 0.56f, Fill(Ink));
            c.DrawCircle(px + (-0.18f * cos + 0.2f * sin) * er, py + (-0.18f * sin - 0.2f * cos) * er, er * 0.17f, Fill(SKColors.White));
        }

        c.Restore();
    }

    /// <summary>Apple, orange, pear or plum, by turns.</summary>
    public void Fruit(SKCanvas c, int kind, float x, float y, float r, float scale = 1)
    {
        kind = (kind % 4 + 4) % 4;
        if (r * scale < 0.5f)
        {
            return;
        }

        Shade(c, x, y, r * 1.05f * scale);
        int size = Math.Max(4, (int)MathF.Round(r * 2));
        float unit = size / 2f;
        var sprite = Sprite((2 + kind, 0, size, 0), unit * 2.8f, unit * 2.8f, Density * 1.2f, s =>
        {
            s.Translate(unit * 1.4f, unit * 1.5f);
            PaintFruit(s, kind, unit);
        });
        float half = r * 1.4f * scale;
        _image.Color = SKColors.White;
        c.DrawImage(sprite, new SKRect(x - half, y - half - r * 0.1f * scale, x + half, y + half - r * 0.1f * scale), Smooth, _image);
    }

    private static void PaintFruit(SKCanvas c, int kind, float r)
    {
        var color = SKColor.Parse(FruitColors[kind]);
        using var shape = new SKPath();
        if (kind == 0)
        {
            shape.MoveTo(0, -r * 0.62f);
            shape.CubicTo(r * 0.45f, -r * 1.02f, r * 1.12f, -r * 0.6f, r * 0.94f, r * 0.12f);
            shape.CubicTo(r * 0.8f, r * 0.8f, r * 0.36f, r * 1.02f, 0, r * 0.82f);
            shape.CubicTo(-r * 0.36f, r * 1.02f, -r * 0.8f, r * 0.8f, -r * 0.94f, r * 0.12f);
            shape.CubicTo(-r * 1.12f, -r * 0.6f, -r * 0.45f, -r * 1.02f, 0, -r * 0.62f);
        }
        else if (kind == 2)
        {
            shape.MoveTo(0, -r);
            shape.CubicTo(r * 0.5f, -r, r * 0.42f, -r * 0.35f, r * 0.72f, r * 0.05f);
            shape.CubicTo(r * 1.1f, r * 0.6f, r * 0.6f, r * 1.02f, 0, r);
            shape.CubicTo(-r * 0.6f, r * 1.02f, -r * 1.1f, r * 0.6f, -r * 0.72f, r * 0.05f);
            shape.CubicTo(-r * 0.42f, -r * 0.35f, -r * 0.5f, -r, 0, -r);
        }
        else
        {
            shape.AddCircle(0, 0, r * 0.88f);
        }

        using var paint = new SKPaint { IsAntialias = true };
        paint.Shader = SKShader.CreateTwoPointConicalGradient(new(-r * 0.35f, -r * 0.35f), r * 0.08f, new(0, 0), r * 1.15f,
            [Light(color, 0.62f), Light(color, 0.12f), color, Dark(color, 0.45f)], [0, 0.35f, 0.75f, 1], SKShaderTileMode.Clamp);
        c.DrawPath(shape, paint);
        paint.Shader = null;
        paint.IsStroke = true;
        paint.StrokeCap = SKStrokeCap.Round;
        c.Save();
        c.ClipPath(shape, antialias: true);
        paint.Color = Deep.WithAlpha(31);
        paint.StrokeWidth = r * 0.05f;
        using (var grain = new SKPath())
        {
            for (int i = -3; i < 4; i++)
            {
                grain.MoveTo(i * r * 0.3f, -r);
                grain.QuadTo(i * r * 0.42f, 0, i * r * 0.3f, r);
            }

            c.DrawPath(grain, paint);
        }

        c.Restore();
        paint.Color = String;
        paint.StrokeWidth = r * 0.15f;
        using (var stem = new SKPath())
        {
            stem.MoveTo(0, -r * 0.66f);
            stem.QuadTo(r * 0.04f, -r, r * 0.16f, -r * 1.16f);
            c.DrawPath(stem, paint);
        }

        paint.IsStroke = false;
        paint.Color = SKColor.Parse("#2F8A45");
        c.Save();
        c.Translate(r * 0.44f, -r * 0.98f);
        c.RotateDegrees(-20);
        c.DrawOval(0, 0, r * 0.34f, r * 0.15f, paint);
        c.Restore();
    }

    /// <summary>A painted wooden star with rounded points.</summary>
    public void Star(SKCanvas c, float x, float y, float r, SKColor color)
    {
        using var shape = new SKPath();
        for (int i = 0; i < 10; i++)
        {
            float q = i % 2 == 1 ? r * 0.5f : r, a = -MathF.PI / 2 + i * MathF.PI / 5;
            var p = new SKPoint(x + MathF.Cos(a) * q, y + MathF.Sin(a) * q);
            if (i == 0) shape.MoveTo(p); else shape.LineTo(p);
        }

        shape.Close();
        c.Save();
        c.Translate(0, r * 0.16f);
        c.DrawPath(shape, Line(Dark(color, 0.4f), r * 0.28f));
        c.DrawPath(shape, Fill(Dark(color, 0.4f)));
        c.Restore();
        using var shader = SKShader.CreateLinearGradient(new(x - r, y - r), new(x + r, y + r),
            [Light(color, 0.45f), color, Dark(color, 0.12f)], [0, 0.6f, 1], SKShaderTileMode.Clamp);
        var line = Line(SKColors.Black, r * 0.28f);
        line.Shader = shader;
        c.DrawPath(shape, line);
        line.Shader = null;
        var fill = Fill(SKColors.Black);
        fill.Shader = shader;
        c.DrawPath(shape, fill);
        fill.Shader = null;
    }

    /// <summary>A round peg seen from above.</summary>
    public void Peg(SKCanvas c, float x, float y, float r, SKColor color)
    {
        c.DrawCircle(x + 1.5f, y + 3, r, Fill(Shadow.WithAlpha(0x55)));
        using var shader = SKShader.CreateRadialGradient(new(x - r * 0.3f, y - r * 0.3f), r * 1.3f, [Light(color, 0.6f), Dark(color, 0.2f)], SKShaderTileMode.Clamp);
        var fill = Fill(SKColors.Black);
        fill.Shader = shader;
        c.DrawCircle(x, y, r, fill);
        fill.Shader = null;
    }

    /// <summary>A raised wooden block, for obstacles, walls and the round pad's look.</summary>
    public void Block(SKCanvas c, SKRect area, float radius, SKColor color, float depth)
    {
        var low = area;
        low.Offset(0, depth);
        c.DrawRoundRect(low, radius, radius, Fill(Dark(color, 0.5f)));
        using var shader = SKShader.CreateLinearGradient(new(area.Left, area.Top), new(area.Left, area.Bottom),
            [Light(color, 0.3f), color], SKShaderTileMode.Clamp);
        var fill = Fill(SKColors.Black);
        fill.Shader = shader;
        c.DrawRoundRect(area, radius, radius, fill);
        fill.Shader = null;
    }

    public void Text(SKCanvas c, string text, float x, float y, float size, SKColor color, SKTextAlign align = SKTextAlign.Center)
    {
        using var font = new SKFont(Typeface, size) { Subpixel = true };
        c.DrawText(text, x, y + size * 0.35f, align, font, Fill(color));
    }

    public static float Measure(string text, float size)
    {
        using var font = new SKFont(Typeface, size);
        return font.MeasureText(text);
    }

    private SKImage Sprite((int, uint, int, int) key, float width, float height, float scale, Action<SKCanvas> paint)
    {
        if (_sprites.TryGetValue(key, out var found))
        {
            return found;
        }

        if (_sprites.Count > 160)
        {
            foreach (var old in _sprites.Values)
            {
                old.Dispose();
            }

            _sprites.Clear();
        }

        using var surface = SKSurface.Create(new SKImageInfo((int)MathF.Ceiling(width * scale), (int)MathF.Ceiling(height * scale), SKColorType.Rgba8888, SKAlphaType.Premul));
        var info = surface.Canvas;
        info.Clear(SKColors.Transparent);
        info.Scale((int)MathF.Ceiling(width * scale) / width, (int)MathF.Ceiling(height * scale) / height);
        paint(info);
        return _sprites[key] = surface.Snapshot();
    }

    public void Dispose()
    {
        foreach (var sprite in _sprites.Values)
        {
            sprite.Dispose();
        }

        _sprites.Clear();
        _fill.Dispose();
        _stroke.Dispose();
        _image.Dispose();
    }
}
