using Microsoft.Extensions.Logging;
using SkiaSharp.Views.Maui.Controls.Hosting;
using TheSnake.Controls;
using TheSnake.Platforms.Android;
using TheSnake.Services;

namespace TheSnake;

public static class MauiProgram
{
    public static MauiApp CreateMauiApp()
    {
        var builder = MauiApp.CreateBuilder();
        builder
            .UseMauiApp<App>()
            .UseSkiaSharp()
            .ConfigureFonts(fonts =>
            {
                fonts.AddFont("Fredoka-Regular.ttf", "FredokaRegular");
                fonts.AddFont("Fredoka-Medium.ttf", "FredokaMedium");
                fonts.AddFont("Fredoka-SemiBold.ttf", "FredokaSemiBold");
            })
            .ConfigureMauiHandlers(handlers => handlers.AddHandler<AdBannerView, AdBannerHandler>());

        builder.Services.AddSingleton<AppSettings>();
        builder.Services.AddSingleton<ProgressStore>();
        builder.Services.AddSingleton<Feedback>();
        builder.Services.AddSingleton<ISoundService, AndroidSoundService>();
        builder.Services.AddSingleton<IAdService, AdMobService>();
        builder.Services.AddSingleton<IStoreService, PlayBillingService>();
        builder.Services.AddTransient<IFrameTicker, ChoreographerTicker>();
        builder.Services.AddSingleton<IGamesService, PlayGamesService>();
        builder.Services.AddSingleton<INearbyService, NearbyConnectionsService>();

#if DEBUG
        builder.Logging.AddDebug();
#endif

        LoadCanvasFont();
        return builder.Build();
    }

    /// <summary>Scores and numbers drawn on the board use the same font as the rest of the app.</summary>
    private static void LoadCanvasFont()
    {
        try
        {
            using var stream = FileSystem.OpenAppPackageFileAsync("Fredoka-SemiBold.ttf").GetAwaiter().GetResult();
            using var copy = new MemoryStream();
            stream.CopyTo(copy);
            copy.Position = 0;
            Rendering.ToyBox.Typeface = SkiaSharp.SKTypeface.FromStream(copy) ?? SkiaSharp.SKTypeface.Default;
        }
        catch (IOException)
        {
            // The phone's own font is a fine stand in.
        }
    }
}
