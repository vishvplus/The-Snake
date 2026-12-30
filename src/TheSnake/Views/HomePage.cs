using TheSnake.Controls;
using TheSnake.Core;
using TheSnake.Rendering;
using TheSnake.Services;
using TheSnake.Ui;

namespace TheSnake.Views;

/// <summary>Home is the level map: the snake grows one bead for every level cleared.</summary>
public sealed class HomePage : ToyPage
{
    private readonly ProgressStore _store = ServiceHelper.Get<ProgressStore>();
    private readonly AppSettings _settings = ServiceHelper.Get<AppSettings>();
    private readonly IStoreService _shop = ServiceHelper.Get<IStoreService>();
    private readonly IAdService _ads = ServiceHelper.Get<IAdService>();
    private readonly IGamesService _games = ServiceHelper.Get<IGamesService>();
    private readonly TrailArt _trail = new();
    private readonly ArtView _map;
    private readonly Label _level = Kit.Heading("");
    private readonly Label _goal = Kit.Body("");
    private readonly Label _stars = Kit.Strong("");
    private readonly Grid _modes = new() { ColumnSpacing = 10, RowSpacing = 10 };
    private readonly Grid _body;
    private readonly View _top;
    private readonly View _bottom;
    private IDispatcherTimer? _life;
    private bool _started;
    private bool _blink;
    private bool _tongue;
    private int _beat;
    private bool _opening;

    public HomePage()
    {
        _map = new ArtView((c, toys, look, w, h) => _trail.Draw(c, toys, look, w, h, Progress.CurrentLevel, _blink, _tongue), input: true);
        _map.Tapped += OnMapTapped;

        var starCount = new HorizontalStackLayout { Spacing = 6, Children = { new ArtView((c, toys, look, w, h) => toys.Star(c, w / 2, h / 2 - 1, w * 0.36f, SkiaSharp.SKColor.Parse(look.Lcd ? look.Text : "#F3B32A"))) { WidthRequest = 26, HeightRequest = 26 }, _stars }, HorizontalOptions = LayoutOptions.Center, VerticalOptions = LayoutOptions.Center };
        var starButton = new ToyButton("Stars and missions", main: false, () => _ = ShowStarsAsync(), starCount, height: 48) { WidthRequest = 88 };
        var title = Kit.Title("The Snake");
        title.VerticalOptions = LayoutOptions.Center;
        var top = new Grid { ColumnDefinitions = { new ColumnDefinition(GridLength.Star), new ColumnDefinition(GridLength.Auto), new ColumnDefinition(GridLength.Auto) }, ColumnSpacing = 10, Padding = new Thickness(20, 12, 20, 0) };
        top.Add(title);
        top.Add(starButton, 1);
        top.Add(Kit.Icon("Settings", Icons.Settings, () => Open(() => new SettingsPage())), 2);
        _top = top;

        _bottom = new VerticalStackLayout
        {
            Padding = new Thickness(20, 0, 20, 14),
            Spacing = 12,
            VerticalOptions = LayoutOptions.End,
            Children =
            {
                new VerticalStackLayout { Spacing = 2, Children = { _level, _goal } },
                Kit.Primary("Play", () => PlayLevel(Progress.CurrentLevel)),
                _modes,
            },
        };

        _body = [];
        Layer.RowDefinitions = [new RowDefinition(GridLength.Star), new RowDefinition(GridLength.Auto)];
        Layer.Add(_body);
        Layer.Add(new AdStrip(), 0, 1);
        Arrange(landscape: false);
        Layer.SizeChanged += (_, _) => Dispatcher.Dispatch(() =>
        {
            if (Layer.Width > 0)
            {
                Arrange(Layer.Width > Layer.Height);
                ShowModes();
            }
        });
        _shop.EntitlementChanged += (_, _) => MainThread.BeginInvokeOnMainThread(Refresh);
    }

    private PlayerProgress Progress => _store.Progress;

    private static uint NewSeed() => (uint)Random.Shared.Next() & Seeds.SeedMask;

    /// <summary>Upright: map over buttons. Sideways: map on the left, everything else on the right.</summary>
    private void Arrange(bool landscape)
    {
        double side = landscape ? 0 : Math.Max(0, (Layer.Width - 560) / 2);
        _body.Margin = new Thickness(side, 0);
        _body.Children.Clear();
        _body.RowDefinitions = landscape
            ? [new RowDefinition(GridLength.Auto), new RowDefinition(GridLength.Star)]
            : [new RowDefinition(GridLength.Auto), new RowDefinition(GridLength.Star), new RowDefinition(GridLength.Auto)];
        _body.ColumnDefinitions = landscape
            ? [new ColumnDefinition(GridLength.Star), new ColumnDefinition(GridLength.Star)]
            : [new ColumnDefinition(GridLength.Star)];
        if (landscape)
        {
            _body.Add(_map);
            Grid.SetRowSpan(_map, 2);
            _body.Add(_top, 1);
            _body.Add(_bottom, 1, 1);
        }
        else
        {
            _body.Add(_top);
            _body.Add(_map, 0, 1);
            Grid.SetRowSpan(_map, 1);
            _body.Add(_bottom, 0, 2);
        }
    }

    protected override async void OnAppearing()
    {
        base.OnAppearing();
        _opening = false;
        ThemeManager.ApplySaved();
        Refresh();
        StartLife();
        if (_started)
        {
            return;
        }

        _started = true;
        if (CrashLog.TakeLast() is { } report)
        {
            _ = ShowCrashReportAsync(report);
        }

        // Restore Remove ads first, so a paying player never sees an ad request.
        await _shop.RefreshAsync();
        Refresh();
        if (!_shop.IsAdFree)
        {
            await _ads.InitializeAsync();
        }

        // Play Games v2 signs in on its own. This only reads the result.
        await _games.RefreshSignInAsync();
    }

    protected override void OnDisappearing()
    {
        base.OnDisappearing();
        _life?.Stop();
    }

    /// <summary>The snake blinks and tastes the air now and then. Only redraws when something changes.</summary>
    private void StartLife()
    {
        if (_settings.ReduceMotion)
        {
            return;
        }

        if (_life is null)
        {
            _life = Dispatcher.CreateTimer();
            _life.Interval = TimeSpan.FromMilliseconds(130);
            _life.Tick += (_, _) =>
            {
                _beat = (_beat + 1) % 40;
                bool blink = _beat is 0 or 27, tongue = _beat is >= 14 and < 18;
                if (blink != _blink || tongue != _tongue)
                {
                    (_blink, _tongue) = (blink, tongue);
                    _map.InvalidateSurface();
                }
            };
        }

        _life.Start();
    }

    private void Refresh()
    {
        Progression.EnsureMissions(Progress, Seeds.TodayUtc());
        int level = Progress.CurrentLevel;
        _level.Text = $"Level {level}";
        _goal.Text = GoalText(level);
        _stars.Text = Progress.TotalStars.ToString("N0");
        SemanticProperties.SetDescription(_map, $"Level map. You are on level {level}.");
        _map.InvalidateSurface();

        ShowModes();
    }

    /// <summary>
    /// Every mode that can be played now. Nearby Battle is always here, because a friend who has just installed
    /// the game must be able to join. Two in a row upright and three sideways, where there is less height.
    /// </summary>
    private void ShowModes()
    {
        bool wide = Layer.Width > Layer.Height;
        ToyButton Mode(string name, Action onClick) => new(name, main: false, onClick, height: 48, fontSize: wide ? 14 : 17);
        List<ToyButton> buttons =
        [
            Mode("Endless", () => Start(Arenas.Endless(NewSeed()), "endless")),
            Mode("Retro 97", () => _ = ChooseRetroAsync()),
            Mode("Bank It", () => _ = StartBankAsync()),
            Mode("Nearby Battle", () => Open(() => new BattlePage())),
            .. Progression.Stops.Where(s => Progression.IsOpen(Progress, s)).Select(s => Mode(s.Name, () => StartStop(s))),
        ];
        int columns = wide ? 3 : 2;
        _modes.Children.Clear();
        _modes.ColumnDefinitions = [.. Enumerable.Range(0, columns).Select(_ => new ColumnDefinition(GridLength.Star))];
        _modes.RowDefinitions = [.. Enumerable.Range(0, (buttons.Count + columns - 1) / columns).Select(_ => new RowDefinition(GridLength.Auto))];
        for (int i = 0; i < buttons.Count; i++)
        {
            _modes.Add(buttons[i], i % columns, i / columns);
        }

        // The last button fills its row, so there is never a gap.
        Grid.SetColumnSpan(buttons[^1], columns - (buttons.Count - 1) % columns);
    }

    private static string GoalText(int level)
    {
        int goal = Levels.GoalFor(level);
        return Levels.HasWalls(level) ? $"Eat {goal} fruit. The walls are solid here" : $"Eat {goal} fruit without hitting your tail";
    }

    private void OnMapTapped(float x, float y)
    {
        var (level, stop) = _trail.Hit(x, y);
        if (stop is not null)
        {
            if (Progression.IsOpen(Progress, stop))
            {
                StartStop(stop);
            }
            else
            {
                _ = Dialogs.AlertAsync(stop.Name, $"{Describe(stop)} Opens when your snake reaches level {stop.Level}.");
            }
        }
        else if (level == Progress.CurrentLevel)
        {
            PlayLevel(level);
        }
        else if (level > 0 && level < Progress.CurrentLevel)
        {
            _ = ShowLevelAsync(level);
        }
    }

    private static string Describe(TrailStop stop) =>
        stop == Progression.DailyRun ? "One board a day, the same for everyone. Your first try counts for the day."
        : "A new board with blocks every week.";

    private async Task ShowLevelAsync(int level)
    {
        int stars = Progress.LevelStars.GetValueOrDefault(level, 1);
        bool play = await Sheets.ShowAsync<bool>($"Level {level}", $"{GoalText(level)}. Your best is {stars} of 3 stars.", h => [Kit.Primary("Play again", () => h.Close(true))]);
        if (play)
        {
            PlayLevel(level);
        }
    }

    private void PlayLevel(int level) => Open(() => new GamePage(Levels.Get(level, NewSeed()).Setup, $"level:{level}", level));

    private void StartStop(TrailStop stop)
    {
        var today = Seeds.TodayUtc();
        if (stop == Progression.DailyRun)
        {
            Start(Arenas.DailyRun(today), "daily");
        }
        else
        {
            Start(Arenas.WeeklyArena(today), "weekly:" + Seeds.WeekKey(today));
        }
    }

    /// <summary>The one rule that is new to everyone is explained once, before the first game.</summary>
    private async Task StartBankAsync()
    {
        if (!Preferences.Default.Get("bank.explained", false))
        {
            bool play = await Sheets.ShowAsync<bool>("Bank It", "Fruit fills a pot, and each one is worth more than the last. Tap Bank to keep the pot and start a new one. Crash first and the pot is gone.",
                h => [Kit.Primary("Play", () => h.Close(true))]);
            if (!play)
            {
                return;
            }

            Preferences.Default.Set("bank.explained", true);
        }

        Start(Arenas.BankIt(NewSeed()), "bank");
    }

    private void Start(GameSetup setup, string bestKey) => Open(() => new GamePage(setup, bestKey));

    private void Open(Func<Page> page)
    {
        if (_opening)
        {
            return; // A quick double tap must not open two games.
        }

        _opening = true;
        _ = Navigation.PushAsync(page(), animated: false);
    }

    private async Task ChooseRetroAsync()
    {
        int variant = _settings.RetroVariant, speed = _settings.RetroLevel;
        bool purist = _settings.Purist;
        var names = Enum.GetValues<RetroVariant>().Select(Arenas.RetroName).ToList();
        bool play = await Sheets.ShowAsync<bool>("Retro 97", "The 1997 phone rules: one speed, critters and mazes on a green screen.", h =>
        [
            Kit.Strong("Board"),
            new Segments(names, variant, i => variant = i, columns: 3),
            Kit.Strong("Speed"),
            new Segments([.. Enumerable.Range(1, 9).Select(l => l.ToString())], speed - 1, i => speed = i + 1),
            Kit.Strong("Rules"),
            new Segments(["Classic", "Strict 1997"], purist ? 1 : 0, i => purist = i == 1),
            Kit.Primary("Play", () => h.Close(true)),
        ]);
        if (!play)
        {
            return;
        }

        _settings.RetroVariant = variant;
        _settings.RetroLevel = speed;
        _settings.Purist = purist;
        var v = (RetroVariant)variant;
        Start(Arenas.Retro(NewSeed(), speed, v, purist), $"retro:{v}:{speed}:{(purist ? "purist" : "classic")}");
    }

    private async Task ShowStarsAsync()
    {
        string? next = await Sheets.ShowAsync<string>("Stars and missions", NextLook(), h =>
        {
            var missions = new VerticalStackLayout { Spacing = 10 };
            foreach (var m in Progress.Missions)
            {
                missions.Children.Add(Kit.Row(Kit.Strong(m.Text), Kit.Body(m.Done ? "Done" : $"{Math.Min(m.Progress, m.Target)} of {m.Target}")));
            }

            Progress.Best.TryGetValue("endless", out int endless);
            Progress.Best.TryGetValue("daily", out int daily);
            var bests = new VerticalStackLayout { Spacing = 10, Children = { Kit.Row(Kit.Strong("Endless best"), Kit.Body(endless.ToString("N0"))) } };
            if (Progress.Best.TryGetValue("bank", out int bank))
            {
                bests.Children.Add(Kit.Row(Kit.Strong("Bank It best"), Kit.Body(bank.ToString("N0"))));
            }

            if (Progression.IsOpen(Progress, Progression.DailyRun))
            {
                bests.Children.Add(Kit.Row(Kit.Strong("Daily Run best"), Kit.Body(daily.ToString("N0"))));
                bests.Children.Add(Kit.Row(Kit.Strong("Daily Run streak"), Kit.Body(Progress.StreakDays == 1 ? "1 day" : $"{Progress.StreakDays} days")));
            }

            return
            [
                Kit.Strong("Today's missions, one star each"),
                Kit.Panel(missions, "Surface"),
                Kit.Panel(bests, "Surface"),
                Kit.Secondary("Leaderboards", () => h.Close("boards")),
                Kit.Secondary("Play a friend's code", () => h.Close("code")),
            ];
        });
        if (next == "boards")
        {
            await ShowBoardsAsync();
        }
        else if (next == "code")
        {
            await EnterCodeAsync();
        }
    }

    private string NextLook()
    {
        int stars = Progress.TotalStars;
        var next = Progression.LookUnlocks.FirstOrDefault(l => !Progression.IsLookOpen(Progress, l.Look));
        return next.Look is null
            ? $"You have {stars} stars and every look is open."
            : $"You have {(stars == 1 ? "1 star" : $"{stars} stars")}. {next.Stars - stars} more open the {next.Look} look.";
    }

    private async Task ShowBoardsAsync()
    {
        if (!_games.IsConfigured)
        {
            await Dialogs.AlertAsync("Leaderboards", "Leaderboards open when the game is on Google Play. Until then your best scores are kept on this phone.");
            return;
        }

        await _games.ShowLeaderboardAsync();
    }

    private async Task EnterCodeAsync()
    {
        string? code = await Dialogs.PromptAsync("Play a friend's code", "Type the 8 letters and numbers they shared.", "K7Q2M9XA", "Play", maxLength: 10);
        if (string.IsNullOrWhiteSpace(code))
        {
            return;
        }

        if (!ChallengeCode.TryDecode(code, out var setup))
        {
            await Dialogs.AlertAsync("Code not found", "Check the letters and try again.");
            return;
        }

        Start(setup, "challenge:" + ChallengeCode.Encode(setup));
    }

    private Task ShowCrashReportAsync(string report) => Sheets.ShowAsync<object>("Sorry, the game closed",
        "The Snake stopped unexpectedly last time. Sharing the report helps fix it. It holds the error details and nothing personal.", h =>
        [
            Kit.Primary("Share report", async () =>
            {
                h.Close(null);
                await Share.Default.RequestAsync(new ShareTextRequest { Title = "The Snake crash report", Text = report });
            }),
            Kit.Secondary("Not now", () => h.Close(null)),
        ]);
}
