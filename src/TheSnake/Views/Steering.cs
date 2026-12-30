using SkiaSharp.Views.Maui;
using TheSnake.Controls;
using TheSnake.Core;
using TheSnake.Rendering;

namespace TheSnake.Views;

/// <summary>
/// Turns fingers into directions for the game and battle screens. A finger on the round pad steers by where
/// it is, and may slide around. A finger anywhere else swipes. The newest finger always wins, and everything
/// reacts on touch or during the drag, never on release.
/// </summary>
public sealed class Steering
{
    private readonly SwipeReader _swipe = new();
    private long _finger = -1;
    private bool _onPad;

    public Steering(SceneView view, Func<GameLayout> layout)
    {
        Layout = layout;
        view.Finger += OnFinger;
    }

    /// <summary>A direction on the screen, before any turn for sideways boards.</summary>
    public event Action<Direction>? Turned;

    /// <summary>Raised when the pressed side of the pad changes.</summary>
    public event Action? HeldChanged;

    public Direction? Held { get; private set; }

    public bool Enabled { get; set; } = true;

    private Func<GameLayout> Layout { get; }

    public void Release()
    {
        _finger = -1;
        SetHeld(null);
    }

    private void OnFinger(long id, SKTouchAction action, float x, float y)
    {
        switch (action)
        {
            case SKTouchAction.Pressed when Enabled:
                _finger = id;
                _onPad = Layout().InPad(x, y);
                if (_onPad)
                {
                    Aim(x, y);
                }
                else
                {
                    SetHeld(null);
                    _swipe.Start(x, y);
                }

                break;

            case SKTouchAction.Moved when id == _finger && Enabled:
                if (_onPad)
                {
                    Aim(x, y);
                }
                else if (_swipe.Move(x, y) is { } direction)
                {
                    Turned?.Invoke(direction);
                }

                break;

            case SKTouchAction.Released or SKTouchAction.Cancelled when id == _finger:
                // A quick flick on a busy phone can end before any movement is reported, so the end counts too.
                if (action == SKTouchAction.Released && Enabled && !_onPad && _swipe.Move(x, y) is { } last)
                {
                    Turned?.Invoke(last);
                }

                Release();
                break;
        }
    }

    private void Aim(float x, float y)
    {
        var direction = Layout().PadDirection(x, y, Held);
        if (direction is { } d && d != Held)
        {
            SetHeld(d);
            Turned?.Invoke(d);
        }
    }

    private void SetHeld(Direction? held)
    {
        if (Held != held)
        {
            Held = held;
            HeldChanged?.Invoke();
        }
    }

    /// <summary>Asks Android not to treat swipes over the steering area as the back gesture.</summary>
    public static void KeepBackGestureAway(SceneView view, GameLayout l)
    {
#if ANDROID
        if (view.Handler?.PlatformView is Android.Views.View native)
        {
            float d = SceneView.Density, middle = l.HasPad ? l.PadY : l.BoardY + l.BoardHeight * 0.6f;
            AndroidX.Core.View.ViewCompat.SetSystemGestureExclusionRects(native,
                [new Android.Graphics.Rect(0, (int)((middle - 100) * d), (int)(l.Width * d), (int)((middle + 100) * d))]);
        }
#endif
    }
}
