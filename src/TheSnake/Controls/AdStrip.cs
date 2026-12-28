using TheSnake.Services;
using TheSnake.Ui;

namespace TheSnake.Controls;

/// <summary>
/// The one banner, at the bottom of the home and result screens and never while playing. Its height is held
/// before an ad loads so nothing jumps. With no ad to show it offers Remove ads. It is gone once that is bought.
/// </summary>
public sealed class AdStrip : ContentView
{
    private readonly IAdService _ads = ServiceHelper.Get<IAdService>();
    private readonly IStoreService _store = ServiceHelper.Get<IStoreService>();
    private readonly Label _house = Kit.Strong("Remove ads");
    private readonly Grid _root = [];
    private AdBannerView? _banner;

    public AdStrip()
    {
        _house.HorizontalTextAlignment = _house.VerticalTextAlignment = TextAlignment.Center;
        _root.SetDynamicResource(BackgroundColorProperty, "SurfaceRaised");
        _root.Add(_house);
        Content = _root;

        var tap = new TapGestureRecognizer();
        tap.Tapped += async (_, _) => await RemoveAdsFlow.RunAsync();
        _house.GestureRecognizers.Add(tap);

        Loaded += (_, _) =>
        {
            _ads.StateChanged += OnStateChanged;
            _store.EntitlementChanged += OnStateChanged;
            Refresh();
        };
        Unloaded += (_, _) =>
        {
            _ads.StateChanged -= OnStateChanged;
            _store.EntitlementChanged -= OnStateChanged;
        };
    }

    private void OnStateChanged(object? sender, EventArgs e) => MainThread.BeginInvokeOnMainThread(Refresh);

    private void Refresh()
    {
        if (_store.IsAdFree)
        {
            IsVisible = false;
            if (_banner is not null)
            {
                _root.Remove(_banner);
                _banner = null;
            }

            return;
        }

        IsVisible = true;
        _house.Text = _store.RemoveAdsPrice is { } price ? $"Remove ads for {price}" : "Remove ads";
        double width = DeviceDisplay.MainDisplayInfo.Width / DeviceDisplay.MainDisplayInfo.Density;
        double height = _ads.BannerHeight(width);
        HeightRequest = height > 0 ? height : 50;

        if (_ads.CanRequestAds && _banner is null)
        {
            _banner = new AdBannerView();
            _banner.LoadedChanged += (_, loaded) => MainThread.BeginInvokeOnMainThread(() => _house.IsVisible = !loaded);
            _root.Add(_banner);
        }
    }
}
