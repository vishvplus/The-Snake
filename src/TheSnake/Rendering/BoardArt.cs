using SkiaSharp;
using TheSnake.Core;

namespace TheSnake.Rendering;

/// <summary>The still parts of a board: tray, squares, pegs or walls, and wooden blocks.</summary>
public static class BoardArt
{
    /// <summary>Turns the canvas so (0, 0) is the board's first square. Sideways screens show the board turned.</summary>
    public static void Enter(SKCanvas c, GameLayout l, int width)
    {
        c.Translate(l.BoardX, l.BoardY + (l.Landscape ? width * l.Cell : 0));
        if (l.Landscape)
        {
            c.RotateDegrees(-90);
        }
    }

    /// <summary>The solid wall that closes in during a battle, covering a number of rings from the edge.</summary>
    public static void DrawClosed(SKCanvas c, ToyBox toys, Look look, GameLayout l, int cols, int rows, int rings)
    {
        float cell = l.Cell, rim = GameLayout.Margin;
        var peg = SKColor.Parse(look.Peg);
        var open = new SKRect(rings * cell, rings * cell, (cols - rings) * cell, (rows - rings) * cell);
        var tray = new SKRect(-rim, -rim, cols * cell + rim, rows * cell + rim);
        c.Save();
        Enter(c, l, cols);
        c.Save();
        c.ClipRoundRect(new SKRoundRect(tray, 10), antialias: true);
        c.ClipRect(open, SKClipOperation.Difference);
        if (look.Lcd)
        {
            c.DrawRect(tray, toys.Fill(peg));
        }
        else
        {
            toys.Wood(c, tray, peg, ToyBox.Dark(peg, 0.6f), 13, 0.4f, 7);
        }

        c.Restore();
        if (!look.Lcd)
        {
            c.DrawRect(open, toys.Line(ToyBox.Dark(peg, 0.45f), 3));
            using var inner = new SKPaint { Shader = SKShader.CreateLinearGradient(new(0, open.Top), new(0, open.Top + 10), [new SKColor(40, 20, 5, 0x66), new SKColor(40, 20, 5, 0)], SKShaderTileMode.Clamp) };
            c.DrawRect(open.Left, open.Top, open.Width, 10, inner);
        }

        c.Restore();
    }

    public static void Draw(SKCanvas c, ToyBox toys, Look look, GameLayout l, int cols, int rows, bool wrap, IReadOnlySet<GridPoint> blocks)
    {
        float cell = l.Cell, w = cols * cell, h = rows * cell, rim = GameLayout.Margin;
        var peg = SKColor.Parse(look.Peg);
        var a = SKColor.Parse(look.BoardA);
        c.Save();
        Enter(c, l, cols);
        if (look.Lcd)
        {
            c.DrawRect(0, 0, w, h, toys.Fill(a));
            float line = wrap ? 1.5f : 4;
            c.DrawRect(-line / 2 - 1, -line / 2 - 1, w + line + 2, h + line + 2, toys.Line(peg.WithAlpha((byte)(wrap ? 110 : 255)), line));
            foreach (var o in blocks)
            {
                c.DrawRect(o.X * cell + 1, o.Y * cell + 1, cell - 2, cell - 2, toys.Fill(peg));
            }

            c.Restore();
            return;
        }

        var tray = new SKRect(-rim, -rim, w + rim, h + rim);
        using (var blur = new SKPaint { Color = new SKColor(40, 20, 5, 0x66), MaskFilter = SKMaskFilter.CreateBlur(SKBlurStyle.Normal, 5), IsAntialias = true })
        {
            var shadow = tray;
            shadow.Offset(l.Landscape ? -7 : 0, l.Landscape ? 0 : 7);
            c.DrawRoundRect(shadow, 10, 10, blur);
        }

        c.Save();
        c.ClipRoundRect(new SKRoundRect(tray, 10), antialias: true);
        var grain = SKColor.Parse(look.Grain);
        toys.Wood(c, tray, wrap ? SKColor.Parse(look.BoardB) : peg, wrap ? grain : ToyBox.Dark(peg, 0.6f), 7, wrap ? 0.3f : 0.4f, 5);
        c.Restore();

        c.Save();
        c.ClipRect(new SKRect(0, 0, w, h));
        c.DrawRect(0, 0, w, h, toys.Fill(a));
        var other = toys.Fill(SKColor.Parse(look.BoardB));
        for (int x = 0; x < cols; x++)
        {
            for (int y = 0; y < rows; y++)
            {
                if ((x + y) % 2 == 1)
                {
                    c.DrawRect(x * cell, y * cell, cell, cell, other);
                }
            }
        }

        if (look.Name is not ("Felt" or "Beach"))
        {
            // Grain over the painted squares, on a see through plank.
            toys.Wood(c, new SKRect(0, 0, w, h), SKColors.Transparent, grain, 21, 0.2f * look.GrainStrength, 8);
        }

        c.Restore();
        if (wrap)
        {
            float r = cell * 0.17f;
            for (int x = 0; x <= cols; x++)
            {
                toys.Peg(c, x * cell, 0, r, peg);
                toys.Peg(c, x * cell, h, r, peg);
            }

            for (int y = 1; y < rows; y++)
            {
                toys.Peg(c, 0, y * cell, r, peg);
                toys.Peg(c, w, y * cell, r, peg);
            }
        }
        else
        {
            // A solid raised rim: nothing gets through.
            c.DrawRoundRect(-rim / 2, -rim / 2, w + rim, h + rim, 6, 6, toys.Line(ToyBox.Dark(peg, 0.45f), rim));
            c.DrawRoundRect(-rim / 2, -rim / 2 - 1.5f, w + rim, h + rim, 6, 6, toys.Line(ToyBox.Light(peg, 0.12f), rim - 3));
            using var inner = new SKPaint { Shader = SKShader.CreateLinearGradient(new(0, 0), new(0, 10), [new SKColor(40, 20, 5, 0x66), new SKColor(40, 20, 5, 0)], SKShaderTileMode.Clamp) };
            c.DrawRect(0, 0, w, 10, inner);
        }

        foreach (var o in blocks)
        {
            c.DrawRoundRect(o.X * cell + 2, o.Y * cell + 5, cell - 1, cell - 1, 5, 5, toys.Fill(new SKColor(40, 20, 5, 0x40)));
        }

        foreach (var o in blocks.OrderBy(o => o.Y))
        {
            toys.Block(c, new SKRect(o.X * cell + 1, o.Y * cell, (o.X + 1) * cell - 1, (o.Y + 1) * cell - 4), cell * 0.2f, peg, 3);
        }

        c.Restore();
    }
}
