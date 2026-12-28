using TheSnake.Core;

namespace TheSnake.Rendering;

/// <summary>
/// The line a snake's beads sit on. It joins squares across the board edge, and rounds the corners so the
/// body bends like jointed wood. Distances are in squares, measured back from the head.
/// </summary>
public sealed class BodyPath
{
    private const float Rounding = 0.42f;

    private readonly List<(float X, float Y)> _points = [];
    private readonly List<float> _along = [];

    public float Length => _along.Count == 0 ? 0 : _along[^1];

    public (float X, float Y) Head => _points[0];

    public IReadOnlyList<(float X, float Y)> Points => _points;

    /// <param name="slide">How far the head has moved into its next square, from 0 to 1.</param>
    public void Build(IReadOnlyList<GridPoint> cells, Direction heading, float slide, int width, int height)
    {
        _points.Clear();
        _along.Clear();
        var (dx, dy) = heading.Delta();
        float x = cells[0].X, y = cells[0].Y;
        if (slide > 0.001f)
        {
            Add(x + dx * slide, y + dy * slide);
        }

        Add(x, y);
        for (int i = 1; i < cells.Count; i++)
        {
            x += Step(cells[i].X - cells[i - 1].X, width);
            y += Step(cells[i].Y - cells[i - 1].Y, height);
            Add(x, y);
        }
    }

    /// <summary>A neighbour on the far side of the board is really one square away.</summary>
    private static int Step(int delta, int size) => delta > 1 ? delta - size : delta < -1 ? delta + size : delta;

    private void Add(float x, float y)
    {
        _along.Add(_points.Count == 0 ? 0 : _along[^1] + MathF.Abs(x - _points[^1].X) + MathF.Abs(y - _points[^1].Y));
        _points.Add((x, y));
    }

    private (float X, float Y) At(float distance)
    {
        if (_points.Count == 1)
        {
            return _points[0];
        }

        distance = Math.Clamp(distance, 0, Length);
        int i = 1;
        while (i < _along.Count - 1 && _along[i] < distance)
        {
            i++;
        }

        float span = _along[i] - _along[i - 1], t = span <= 0 ? 0 : (distance - _along[i - 1]) / span;
        return (_points[i - 1].X + (_points[i].X - _points[i - 1].X) * t, _points[i - 1].Y + (_points[i].Y - _points[i - 1].Y) * t);
    }

    /// <summary>Position and direction at a distance behind the head.</summary>
    public (float X, float Y, float Angle) Sample(float distance)
    {
        var a = At(distance - Rounding);
        var b = At(distance);
        var c = At(distance + Rounding);
        return ((a.X + b.X * 2 + c.X) / 4, (a.Y + b.Y * 2 + c.Y) / 4, MathF.Atan2(a.Y - c.Y, a.X - c.X));
    }
}
