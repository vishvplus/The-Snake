using TheSnake.Core;

namespace TheSnake.Rendering;

/// <summary>
/// Where everything on the play screen goes, in dp. Upright phones put the score above the board and the
/// steering below it. Sideways, the board fills the height and the score and pad share a side panel.
/// </summary>
public sealed record GameLayout(
    float Width, float Height, bool Landscape, float Cell, float BoardX, float BoardY, float BoardWidth, float BoardHeight,
    float HudX, float HudWidth, float ZoneX, float ZoneY, float ZoneWidth, float ZoneHeight,
    float PadX, float PadY, float PadRadius)
{
    public const float HudHeight = 84;
    public const float Margin = 8;
    public const float PanelWidth = 272;
    public const float MaxPadRadius = 100;

    /// <summary>The pad takes touches a little outside its edge.</summary>
    public const float PadReach = 1.2f;

    /// <summary>Extra room above the pad for the Bank button on sideways screens.</summary>
    public const float BankHeight = 66;

    /// <summary>A resting thumb on the middle of the pad does nothing.</summary>
    public const float PadDeadCentre = 14;

    public bool HasPad => PadRadius > 0;

    public static GameLayout For(float width, float height, int cols, int rows, bool pad, bool leftHand, float hud = HudHeight)
    {
        bool landscape = width > height;
        float cell, bx, by, hudX, hudW, zx, zy, zw, zh;
        if (landscape)
        {
            (cols, rows) = (rows, cols);
            cell = Math.Min((width - PanelWidth - Margin * 2) / cols, (height - Margin * 2) / rows);
            float free = width - PanelWidth;
            float left = leftHand ? PanelWidth : 0;
            bx = left + (free - cell * cols) / 2;
            by = (height - cell * rows) / 2;
            (hudX, hudW) = (leftHand ? 0 : width - PanelWidth, PanelWidth);
            (zx, zy, zw, zh) = (hudX, hud, PanelWidth, height - hud);
        }
        else
        {
            // Short phones give the board more room and the pad less.
            float steering = pad ? Math.Clamp(height * 0.27f, 150, 212) : Math.Clamp(height * 0.14f, 64, 120);
            cell = Math.Min(Math.Min((width - Margin * 2) / cols, (height - hud - Margin - steering) / rows), 48);
            bx = (width - cell * cols) / 2;
            by = hud;
            (hudX, hudW) = (0, width);
            (zx, zy, zw) = (0, by + cell * rows + Margin, width);
            zh = height - zy;
        }

        float r = pad ? Math.Clamp((zh - 24) / 2, 56, MaxPadRadius) : 0;
        float inset = Math.Min(20 + r * PadReach, zw / 2);
        float px = landscape ? zx + zw / 2 : leftHand ? zx + inset : zx + zw - inset;
        return new GameLayout(width, height, landscape, cell, bx, by, cell * cols, cell * rows, hudX, hudW, zx, zy, zw, zh, px, zy + zh / 2 - 2, r);
    }

    /// <summary>Where the Bank button goes: beside the pad, or above it on sideways screens.</summary>
    public (float X, float Y, float Width) BankButton()
    {
        if (Landscape)
        {
            return (HudX + 16, ZoneY - BankHeight, HudWidth - 32);
        }

        const float height = 64;
        bool right = PadX > ZoneX + ZoneWidth / 2;
        float free = HasPad ? (right ? PadX : ZoneWidth - PadX) - PadRadius - 26 : 150;
        float width = Math.Min(170, free);
        float x = right ? ZoneX + 16 : ZoneX + ZoneWidth - 16 - width;
        return (x, PadY - height / 2, width);
    }

    public bool InPad(float x, float y) => HasPad && MathF.Sqrt((x - PadX) * (x - PadX) + (y - PadY) * (y - PadY)) < PadRadius * PadReach;

    /// <summary>
    /// The pad direction under a finger. While sliding, the held direction keeps a few extra degrees so a
    /// thumb resting on a diagonal does not flicker between two directions.
    /// </summary>
    public Direction? PadDirection(float x, float y, Direction? held)
    {
        float dx = x - PadX, dy = y - PadY;
        if (dx * dx + dy * dy < PadDeadCentre * PadDeadCentre)
        {
            return held;
        }

        double angle = (Math.Atan2(dy, dx) * 180 / Math.PI + 450) % 360;
        var direction = (Direction)((int)Math.Round(angle / 90) % 4);
        if (held is { } h && direction != h)
        {
            double away = Math.Abs(angle - (int)h * 90);
            if (Math.Min(away, 360 - away) < 50)
            {
                return h;
            }
        }

        return direction;
    }
}

/// <summary>Turns a dragging finger into directions. The first turn needs 10 dp, further turns in the same drag 20 dp.</summary>
public sealed class SwipeReader
{
    public const float First = 10;
    public const float Next = 20;

    /// <summary>One axis must clearly win, so unclear diagonals wait for more movement.</summary>
    public const float AxisLock = 1.4f;

    private float _x;
    private float _y;
    private float _need;

    public void Start(float x, float y) => (_x, _y, _need) = (x, y, First);

    public Direction? Move(float x, float y)
    {
        float dx = x - _x, dy = y - _y, ax = Math.Abs(dx), ay = Math.Abs(dy);
        if (Math.Max(ax, ay) < _need)
        {
            return null;
        }

        Direction direction;
        if (ax > ay * AxisLock)
        {
            direction = dx > 0 ? Direction.Right : Direction.Left;
        }
        else if (ay > ax * AxisLock)
        {
            direction = dy > 0 ? Direction.Down : Direction.Up;
        }
        else
        {
            return null;
        }

        (_x, _y, _need) = (x, y, Next);
        return direction;
    }
}
