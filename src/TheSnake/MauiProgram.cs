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

        FixMissingMinimumSize();
        LoadCanvasFont();
        return builder.Build();
    }

    /// <summary>
    /// MAUI 10.0.110 turns "no minimum size" (not a number) straight into a whole number when it creates a view.
    /// That gives 0 on ARM phones but the largest number there is on Intel type devices, such as emulators and
    /// some Chromebooks, where every view then becomes endless and the screen stays blank.
    /// </summary>
    private static void FixMissingMinimumSize() =>
        Microsoft.Maui.Handlers.ViewHandler.ViewMapper.AppendToMapping("_InitializeBatchedProperties", (handler, view) =>
        {
            if (handler.PlatformView is not Android.Views.View native)
            {
                return;
            }

            if (double.IsNaN(view.MinimumWidth))
            {
                native.SetMinimumWidth(0);
            }

            if (double.IsNaN(view.MinimumHeight))
            {
                native.SetMinimumHeight(0);
            }
        });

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
