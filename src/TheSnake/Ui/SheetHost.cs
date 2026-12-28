namespace TheSnake.Ui;

/// <summary>Pages that can show in-app sheets.</summary>
public interface IHasSheetHost
{
    SheetHost Sheets { get; }
}

/// <summary>
/// A bottom sheet used for every question and message. It dims the page, slides up and follows the app's look.
/// </summary>
public sealed class SheetHost : Grid
{
    private readonly BoxView _backdrop;
    private readonly Border _card;
    private readonly VerticalStackLayout _body;
    private TaskCompletionSource<object?>? _pending;

    public SheetHost()
    {
        IsVisible = false;
        SafeAreaEdges = new SafeAreaEdges(SafeAreaRegions.Container);
        _backdrop = new BoxView { Color = Colors.Black, Opacity = 0 };
        var dismiss = new TapGestureRecognizer();
        dismiss.Tapped += (_, _) => Close(null);
        _backdrop.GestureRecognizers.Add(dismiss);

        _body = new VerticalStackLayout { Spacing = 14 };
        var grabber = new Border
        {
            WidthRequest = 40,
            HeightRequest = 5,
            StrokeThickness = 0,
            StrokeShape = new Microsoft.Maui.Controls.Shapes.RoundRectangle { CornerRadius = 3 },
            HorizontalOptions = LayoutOptions.Center,
            Margin = new Thickness(0, 0, 0, 4),
        };
        grabber.SetDynamicResource(BackgroundColorProperty, "Stroke");

        _card = new Border
        {
            VerticalOptions = LayoutOptions.End,
            StrokeThickness = 0,
            StrokeShape = new Microsoft.Maui.Controls.Shapes.RoundRectangle { CornerRadius = new CornerRadius(24, 24, 0, 0) },
            Padding = new Thickness(24, 12, 24, 28),
            Content = new ScrollView { VerticalOptions = LayoutOptions.Start, Content = new VerticalStackLayout { Spacing = 0, Children = { grabber, _body } } },
        };
        _card.SetDynamicResource(BackgroundColorProperty, "SurfaceRaised");

        // Swallow taps on the card so they do not reach the backdrop.
        _card.GestureRecognizers.Add(new TapGestureRecognizer());

        Children.Add(_backdrop);
        Children.Add(_card);

        // Full width on phones, a centred 560 dp sheet on tablets.
        Kit.Centre(this, 560, 0, side => _card.Margin = new Thickness(side, 0));
    }

    public bool IsOpen => _pending is not null;

    /// <summary>Shows a sheet built by <paramref name="build"/>. Resolves with the value passed to <see cref="Close"/>, or null if dismissed.</summary>
    public async Task<T?> ShowAsync<T>(string title, string? message, Func<SheetHost, IEnumerable<View>> build)
    {
        if (_pending is not null)
        {
            Close(null);
        }

        _body.Children.Clear();
        var heading = Kit.Heading(title);
        _body.Children.Add(heading);
        if (!string.IsNullOrEmpty(message))
        {
            var text = Kit.Body(message);
            _body.Children.Add(text);
        }

        foreach (var view in build(this))
        {
            _body.Children.Add(view);
        }

        _pending = new TaskCompletionSource<object?>();
        var task = _pending.Task;

        IsVisible = true;
        _card.TranslationY = 500;
        await Task.WhenAll(
            _backdrop.FadeToAsync(0.55, 160, Easing.CubicOut),
            _card.TranslateToAsync(0, 0, 220, Easing.CubicOut));

        var result = await task;
        return result is T value ? value : default;
    }

    /// <summary>Closes the open sheet and resolves its task with <paramref name="result"/>.</summary>
    public async void Close(object? result)
    {
        var pending = _pending;
        if (pending is null)
        {
            return;
        }

        _pending = null;
        await Task.WhenAll(
            _backdrop.FadeToAsync(0, 140, Easing.CubicIn),
            _card.TranslateToAsync(0, Math.Max(400, _card.Height), 160, Easing.CubicIn));
        if (_pending is null)
        {
            IsVisible = false;
        }

        pending.TrySetResult(result);
    }

    /// <summary>Call from OnBackButtonPressed. Returns true when a sheet was open and has been closed.</summary>
    public bool HandleBack()
    {
        if (!IsOpen)
        {
            return false;
        }

        Close(null);
        return true;
    }
}
