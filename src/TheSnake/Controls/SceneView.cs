using SkiaSharp;
using SkiaSharp.Views.Maui;
using SkiaSharp.Views.Maui.Controls;

namespace TheSnake.Controls;

/// <summary>
/// A canvas drawn by the graphics chip, for the moving game. The frame is recorded on the main thread and
/// replayed on the drawing thread, so the two never touch the game state at the same time.
/// </summary>
public sealed class SceneView : SKGLView
{
    private SKPicture? _next;
    private SKPicture? _shown;
    private volatile uint _back = (uint)SKColors.Black;

    public SceneView() => EnableTouchEvents = true;

    /// <summary>Raised on the main thread. Positions are in dp.</summary>
    public event Action<long, SKTouchAction, float, float>? Finger;

    public static float Density => (float)Math.Clamp(DeviceDisplay.MainDisplayInfo.Density, 1, 4);

    public void Show(SKColor back, Action<SKCanvas> draw)
    {
        if (Width <= 0 || Height <= 0)
        {
            return;
        }

        _back = (uint)back;
        float d = Density;
        using var recorder = new SKPictureRecorder();
        var canvas = recorder.BeginRecording(new SKRect(0, 0, (float)Width * d, (float)Height * d));
        canvas.Scale(d);
        draw(canvas);
        Interlocked.Exchange(ref _next, recorder.EndRecording())?.Dispose();
        InvalidateSurface();
    }

    protected override void OnPaintSurface(SKPaintGLSurfaceEventArgs e)
    {
        if (Interlocked.Exchange(ref _next, null) is { } fresh)
        {
            _shown?.Dispose();
            _shown = fresh;
        }

        e.Surface.Canvas.Clear(new SKColor(_back));
        if (_shown is not null)
        {
            e.Surface.Canvas.DrawPicture(_shown);
        }
    }

    protected override void OnTouch(SKTouchEventArgs e)
    {
        float d = Density;
        Finger?.Invoke(e.Id, e.ActionType, e.Location.X / d, e.Location.Y / d);
        e.Handled = true; // Without this Android stops sending the rest of the drag.
    }
}
