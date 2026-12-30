using Microsoft.Maui.Controls.Shapes;
using SkiaSharp;
using TheSnake.Controls;
using TheSnake.Core;
using TheSnake.Rendering;
using TheSnake.Services;
using TheSnake.Ui;
#if ANDROID
using TheSnake.Platforms.Android;
#endif

namespace TheSnake.Views;

/// <summary>Playing, pausing and the result screen. No ad shows while playing.</summary>
public sealed class GamePage : ToyPage
{
    private enum State
    {
        /// <summary>Everything is still until the first press or swipe.</summary>
        Ready,
        Running,
        Paused,
        Ending,
        Over,
    }

    /// <summary>
    /// If a turn arrives once the head is at least this far into its next square, that move is finished
    /// at once and the turn starts straight away, instead of waiting for the next tick.
    /// </summary>
    private const double CommitMoveAt = 0.45;

    private static double s_playedMs;
    private static bool s_breakShown;

    private readonly AppSettings _settings = ServiceHelper.Get<AppSettings>();
    private readonly ProgressStore _store = ServiceHelper.Get<ProgressStore>();
    private readonly Feedback _feedback = ServiceHelper.Get<Feedback>();
    private readonly IFrameTicker _ticker = ServiceHelper.Get<IFrameTicker>();
    private readonly IGamesService _games = ServiceHelper.Get<IGamesService>();
    private readonly SceneView _view = new();
    private readonly GameScene _scene = new();
    private readonly Steering _steering;
    private readonly ToyButton _pause;
    private readonly ToyButton _bank;
    private readonly Grid _pausePanel;
    private readonly Grid _result = new() { IsVisible = false };
    private GameSetup _setup;
    private string _bestKey;
    private int _level;
    private GameEngine _engine;
    private SKImage? _still;
    private Ghost? _ghost;
    private View? _closeRow;
    private State _state = State.Ready;
    private double _accumulatorMs;
    private double _lastFrameMs = -1;
    private double _stateMs;
    private float _artProgress;
    private ArtView? _art;
    private Grid? _resultBody;
    private View? _resultText;
    private Label? _rank;

    public GamePage(GameSetup setup, string bestKey, int level = 0) : base(table: false)
    {
        _setup = setup;
        _bestKey = bestKey;
        _level = level;
        _engine = new GameEngine(setup);
        _steering = new Steering(_view, () => _scene.Layout);
        _steering.Turned += Steer;
        _steering.HeldChanged += () =>
        {
            _scene.Held = _steering.Held;
            Draw();
        };

        _pause = Kit.Icon("Pause", Icons.Pause, Pause);
        _pause.HorizontalOptions = LayoutOptions.Start;
        _bank = Kit.Primary("Bank", BankPot);
        _bank.HorizontalOptions = _bank.VerticalOptions = LayoutOptions.Start;
        _pausePanel = BuildPausePanel();
        Layer.Children.Add(_view);
        Layer.Children.Add(_pause);
        Layer.Children.Add(_bank);
        Layer.Children.Add(_pausePanel);
        Layer.Children.Add(_result);

        // Listen to the view itself, not the page: the page has a size before its children do.
        _view.SizeChanged += (_, _) => Arrange();
        _result.SizeChanged += (_, _) => Dispatcher.Dispatch(ArrangeResult);
        NewGame();
    }

    private bool IsRetro => _setup.Rules == RuleSet.Retro;

    private bool UsesPad => _settings.Controls == ControlScheme.DPad;

    protected override void OnAppearing()
    {
        base.OnAppearing();
        App.WentToBackground += OnBackground;
        App.CameBack += OnCameBack;
#if ANDROID
        KeyInput.Handler = OnKey;
#endif
        if (IsRetro)
        {
            ThemeManager.Apply(Look.Retro);
        }

        _scene.Look = ThemeManager.Current;
        _scene.ReduceMotion = _settings.ReduceMotion;
        Arrange();
        if (_state is State.Ready or State.Running or State.Ending)
        {
            StartTicker();
        }

        // Safety net in case no size event reaches us after layout.
        Dispatcher.DispatchDelayed(TimeSpan.FromMilliseconds(300), Arrange);
    }

    protected override void OnDisappearing()
    {
        base.OnDisappearing();
        App.WentToBackground -= OnBackground;
        App.CameBack -= OnCameBack;
#if ANDROID
        KeyInput.Handler = null;
#endif
        _ticker.Stop();
    }

    protected override bool OnBackButtonPressed()
    {
        if (Sheets.HandleBack())
        {
            return true;
        }

        if (_state == State.Running)
        {
            Pause();
            return true;
        }

        return base.OnBackButtonPressed();
    }

    private void OnBackground(object? sender, EventArgs e) => MainThread.BeginInvokeOnMainThread(() =>
    {
        if (_state == State.Running)
        {
            Pause();
        }
    });

    private void OnCameBack(object? sender, EventArgs e) => MainThread.BeginInvokeOnMainThread(Draw);

    private void NewGame()
    {
        _engine = new GameEngine(_setup);
        _scene.Engine = _engine;
        _ghost = _settings.Ghost ? _store.Ghosts.Find(_bestKey, _setup) : null;
        _scene.Ghost = _ghost;
        _scene.Best = _store.Progress.Best.GetValueOrDefault(_bestKey);
        _accumulatorMs = 0;
        _result.IsVisible = false;
        _pausePanel.IsVisible = false;
        _pause.IsVisible = true;
        _steering.Enabled = true;
        SetHint(_level > 0 && Levels.HasWalls(_level) ? "Solid walls.\n" : "", "to start");
        SetState(State.Ready);
        Arrange();
    }

    private void SetHint(string before, string after) =>
        _scene.Hint = before + (UsesPad ? $"Press a side\n{after}" : $"Swipe anywhere\n{after}");

    // Layout and drawing ------------------------------------------------------------------------------

    private void Arrange()
    {
        float w = (float)_view.Width, h = (float)_view.Height;
        if (w <= 0 || h <= 0)
        {
            return;
        }

        bool wasLandscape = _scene.Layout.Landscape;
        float d = SceneView.Density;
        _scene.Resize(w, h, d, UsesPad, _settings.LeftHand);
        var l = _scene.Layout;
        if (l.Landscape != wasLandscape && _state == State.Running)
        {
            Pause();
        }

        // The table and board never move, so they are painted once and reused in every frame.
        using (var surface = SKSurface.Create(new SKImageInfo((int)MathF.Ceiling(w * d), (int)MathF.Ceiling(h * d), SKColorType.Rgba8888, SKAlphaType.Premul)))
        {
            if (surface is null)
            {
                return;
            }

            surface.Canvas.Scale(d);
            _scene.DrawStill(surface.Canvas);
            _still?.Dispose();
            _still = surface.Snapshot();
        }

        _pause.Margin = new Thickness(l.HudX + l.HudWidth - 64, 14, 0, 0);
        var bank = l.BankButton();
        (_bank.Margin, _bank.WidthRequest) = (new Thickness(bank.X, bank.Y, 0, 0), bank.Width);
        Steering.KeepBackGestureAway(_view, l);
        Draw();
    }

    private void Draw()
    {
        if (_still is not { } still)
        {
            return;
        }

        float w = _scene.Layout.Width, h = _scene.Layout.Height;
        _view.Show(SKColor.Parse(_scene.Look.Table), c =>
        {
            c.DrawImage(still, new SKRect(0, 0, w, h));
            _scene.DrawBoard(c);
            _scene.DrawPad(c);
        });
    }

    // Game loop ---------------------------------------------------------------------------------------

    private void SetState(State state)
    {
        _state = state;
        _stateMs = 0;
        _bank.IsVisible = _setup.Bank && state == State.Running;
        RefreshBank();
        if (state is State.Paused or State.Over)
        {
            _ticker.Stop(); // Nothing moves, so stop drawing to save battery.
        }
        else
        {
            StartTicker();
        }
    }

    /// <summary>The button is always there, and pale while there is nothing to bank.</summary>
    private void RefreshBank() => _bank.Opacity = _engine.Pot > 0 ? 1 : 0.55;

    private void BankPot()
    {
        if (_state != State.Running || _engine.BankPot() is not (> 0 and var banked))
        {
            return;
        }

        _scene.NoticeBank(banked);
        _feedback.Play(Sfx.Golden);
        _feedback.Buzz(20);
        RefreshBank();
    }

    private void StartTicker()
    {
        _lastFrameMs = -1;
        _ticker.Start(OnFrame);
    }

    private void OnFrame(double nowMs)
    {
        double dt = _lastFrameMs < 0 ? 0 : Math.Clamp(nowMs - _lastFrameMs, 0, 100);
        _lastFrameMs = nowMs;
        _stateMs += dt;
        _scene.Advance((float)dt);

        if (_state == State.Running)
        {
            s_playedMs += dt;
            _accumulatorMs += dt;
            while (_state == State.Running && _accumulatorMs >= _engine.TickLengthMs)
            {
                _accumulatorMs -= _engine.TickLengthMs;
                Tick();
            }

            _scene.Slide = (float)(_accumulatorMs / _engine.TickLengthMs);
            _ghost?.Advance(_engine.ElapsedMs + _accumulatorMs);
        }
        else if (_state == State.Ending && _stateMs >= (_engine.IsWon ? GameScene.WinDelayMs : GameScene.EndDelayMs))
        {
            ShowResult();
            return;
        }

        Draw();
    }

    private void Tick()
    {
        int before = _engine.Score + _engine.Pot;
        var events = _engine.Tick();
        if (events == TickEvents.None)
        {
            return;
        }

        _scene.Notice(events, _engine.Score + _engine.Pot - before);
        RefreshBank();
        if (events.HasFlag(TickEvents.Ate))
        {
            _feedback.Play(Sfx.Eat, IsRetro ? 1 : _setup.Bank ? Math.Min(_engine.PotSteps, GameEngine.MaxCombo) : _engine.Combo);
            _feedback.Tick();
        }

        if (events.HasFlag(TickEvents.AteGolden) || events.HasFlag(TickEvents.CritterEaten))
        {
            _feedback.Play(Sfx.Golden);
            _feedback.Buzz(20);
        }

        if (events.HasFlag(TickEvents.PowerUpTaken))
        {
            _feedback.Play(Sfx.PowerUp);
            _feedback.Buzz(20);
        }

        if (events.HasFlag(TickEvents.NearMiss))
        {
            _feedback.Play(Sfx.NearMiss);
        }

        if (events.HasFlag(TickEvents.CritterSpawned))
        {
            _feedback.Play(Sfx.Critter);
        }

        if (events.HasFlag(TickEvents.Died))
        {
            _feedback.Play(Sfx.Death);
            _feedback.Buzz(60);
            SetState(State.Ending);
        }
        else if (events.HasFlag(TickEvents.Won))
        {
            _feedback.Play(Sfx.Win);
            SetState(State.Ending);
        }
    }

    // Steering ----------------------------------------------------------------------------------------

    private void Steer(Direction screen)
    {
        var direction = _scene.Layout.Landscape ? screen.FromLandscapeScreen() : screen;
        if (_state == State.Ready)
        {
            _scene.Hint = "";
            SetState(State.Running);
        }

        if (_state != State.Running)
        {
            return;
        }

        bool turns = direction != _engine.Heading && direction != _engine.Heading.Opposite();
        if (turns && _engine.TurnQueueEmpty && _accumulatorMs >= _engine.TickLengthMs * CommitMoveAt)
        {
            _accumulatorMs = 0;
            Tick();
            if (_state != State.Running)
            {
                Draw();
                return;
            }
        }

        if (_engine.QueueTurn(direction))
        {
            _feedback.Play(Sfx.Turn);
            _scene.Slide = (float)(_accumulatorMs / _engine.TickLengthMs);
            Draw();
        }
    }

    // Pause -------------------------------------------------------------------------------------------

    private Grid BuildPausePanel()
    {
        var stack = new VerticalStackLayout
        {
            Spacing = 14,
            Children =
            {
                Kit.Heading("Paused"),
                new Segments(["Round pad", "Swipe"], UsesPad ? 0 : 1, i => { _settings.Controls = i == 1 ? ControlScheme.Swipe : ControlScheme.DPad; Arrange(); }),
                new Segments(["Left thumb", "Right thumb"], _settings.LeftHand ? 0 : 1, i => { _settings.LeftHand = i == 0; Arrange(); }),
                new Segments(["Sound on", "Sound off"], _settings.Sound ? 0 : 1, i => _settings.Sound = i == 0),
                Kit.Primary("Continue", Continue),
                Kit.Secondary("Start again", NewGame),
                Kit.Secondary("Home", GoHome),
            },
        };
        var card = new Border { Content = stack, Padding = 20, StrokeThickness = 0, StrokeShape = new RoundRectangle { CornerRadius = 24 }, VerticalOptions = LayoutOptions.Center };
        card.SetDynamicResource(BackgroundColorProperty, "SurfaceRaised");
        var scroll = new ScrollView { Content = card };
        var panel = new Grid { IsVisible = false, BackgroundColor = Colors.Black.WithAlpha(0.45f), Children = { scroll } };
        (card.Margin, card.MaximumWidthRequest) = (20, 440);
        return panel;
    }

    private void Pause()
    {
        if (_state is not (State.Running or State.Ready))
        {
            return;
        }

        _steering.Release();
        _steering.Enabled = false;
        _pausePanel.IsVisible = true;
        SetState(State.Paused);
        Draw();
    }

    /// <summary>The snake waits for the first press, so nobody is caught out when they come back.</summary>
    private void Continue()
    {
        _pausePanel.IsVisible = false;
        _steering.Enabled = true;
        SetHint("", _engine.Ticks > 0 ? "to go on" : "to start");
        SetState(State.Ready);
        Draw();
    }

    private void GoHome()
    {
        _ticker.Stop();
        _ = Navigation.PopAsync(animated: false);
    }

    // Result ------------------------------------------------------------------------------------------

    private void ShowResult()
    {
        var today = Seeds.TodayUtc();
        var mode = _setup.Mode;
        bool isLevel = mode == GameMode.Level, cleared = isLevel && _engine.IsWon;
        var reward = Progression.ApplyRun(_store.Progress, new RunSummary(mode, _bestKey, _engine.Score, _engine.FoodsEaten,
            _engine.MaxComboReached, _engine.PowerUpsTaken, _engine.NearMisses, _level, cleared, _setup.GoalFruits), today);
        _store.Save();
        if (_store.Ghosts.Offer(_bestKey, _engine))
        {
            _store.SaveGhosts();
        }

        bool happy = isLevel ? cleared : reward.NewBest || _engine.IsWon;
        int missing = _setup.GoalFruits - _engine.FoodsEaten;
        string title = isLevel ? cleared ? $"Level {_level} cleared" : $"{missing} fruit short"
            : reward.NewBest ? "New best" : _engine.IsWon ? "You filled the board" : IsClose(reward) ? "So close" : ModeName(_setup);
        string line = isLevel
            ? cleared ? reward.TrailGrew ? "Your snake grows another bead" : reward.Stars == 3 ? "All three stars" : "Score more for the next star"
                      : $"You ate {_engine.FoodsEaten} of {_setup.GoalFruits}"
            : mode == GameMode.DailyRun ? reward.RankedDaily ? DayText(_store.Progress.StreakDays) : "Practice. Your first try today is the one that counts"
            : _engine.LostPot > 0 ? $"You lost {_engine.LostPot:N0} in the pot"
            : $"You ate {_engine.FoodsEaten} fruit";

        var notes = new List<string>();
        notes.AddRange(reward.MissionsCompleted.Select(m => $"Mission done, one star: {m.Text}"));
        notes.AddRange(reward.StopsOpened.Select(s => $"{s.Name} is open"));
        notes.AddRange(reward.LooksOpened.Select(l => $"New look in Settings: {l}"));
        BuildResult(title, line, happy, cleared ? reward.Stars : -1, notes, Math.Max(reward.PreviousBest, _engine.Score), !isLevel && !happy ? reward.PreviousBest : 0);

        // Only plausible scores are sent, and only today's first Daily Run.
        var board = IGamesService.BoardFor(mode);
        if (board is { } b && _games.IsConfigured && (mode != GameMode.DailyRun || reward.RankedDaily) && GameEngine.IsPlausibleScore(_engine.Score, _engine.Ticks))
        {
            _games.Submit(b, _engine.Score);
            _ = ShowRankAsync(b);
        }

        _steering.Release();
        _steering.Enabled = false;
        _pause.IsVisible = false;
        _result.IsVisible = true;
        SetState(State.Over);
        ArrangeResult();
        PlayArt();
        SemanticScreenReader.Default.Announce($"{title}. {line}. Score {_engine.Score:N0}.");

        if (_settings.BreakReminderMinutes > 0 && !s_breakShown && s_playedMs > _settings.BreakReminderMinutes * 60_000)
        {
            s_breakShown = true;
            _ = Dialogs.AlertAsync("Time for a break?", $"You have played for over {_settings.BreakReminderMinutes} minutes. Your progress is saved.");
        }
    }

    private bool IsClose(RunReward reward) => reward.PreviousBest > 0 && _engine.Score * 5L >= reward.PreviousBest * 4L;

    private static string DayText(int days) => days <= 1 ? "Today's run counts. Come back tomorrow for a streak" : $"Today's run counts. {days} days in a row";

    private void BuildResult(string title, string line, bool happy, int stars, List<string> notes, int best, int toBeat)
    {
        bool isLevel = _setup.Mode == GameMode.Level;
        _artProgress = _settings.ReduceMotion ? 1 : 0;
        int full = _engine.FoodsEaten, goal = _setup.GoalFruits;
        _art = new ArtView((c, toys, look, w, h) => ResultArt.Draw(c, toys, look, w, h, happy, stars, _artProgress));

        ArtView Beads(int count, float filled) => new((c, toys, look, w, h) =>
        {
            float step = Math.Min(30, w / count);
            GameScene.BeadRow(c, toys, look, (w - step * count) / 2, h / 2, count, step, Math.Min(26, step * 1.15f), filled * Math.Max(0.01f, _artProgress),
                SKColor.Parse(look.Paint), SKColor.Parse(look.PaintAccent));
        }) { HeightRequest = 32 };

        Label Center(Label label)
        {
            label.HorizontalTextAlignment = TextAlignment.Center;
            return label;
        }

        View Number(string value, string name) => new VerticalStackLayout { Children = { Center(Kit.Heading(value)), Center(Kit.Body(name)) } };

        _rank = Center(Kit.Strong(""));
        _rank.IsVisible = false;
        var text = new VerticalStackLayout
        {
            Spacing = 12,
            Padding = new Thickness(24, 0, 24, 14),
            VerticalOptions = LayoutOptions.End,
            Children = { new VerticalStackLayout { Spacing = 4, Children = { Center(Kit.Title(title)), Center(Kit.Body(line)) } } },
        };
        if (isLevel)
        {
            text.Children.Add(Beads(goal, full));
        }

        text.Children.Add(Kit.Pair(Number(_engine.Score.ToString("N0"), "Score"),
            isLevel ? Number($"x{_engine.MaxComboReached}", "Best combo") : Number(best.ToString("N0"), "Best")));
        text.Children.Add(_rank);
        foreach (string note in notes)
        {
            text.Children.Add(Center(Kit.Strong(note)));
        }

        // How near this run came to the best one, right above the button to try again.
        _closeRow = null;
        if (toBeat > 0)
        {
            const int beads = 15;
            int missing = toBeat - _engine.Score;
            string gap = missing == 0 ? "The same as your best" : missing == 1 ? "1 point from your best" : $"{missing:N0} points from your best";
            _closeRow = new VerticalStackLayout { Spacing = 4, Children = { Center(Kit.Strong(gap)), Beads(beads, (float)Math.Floor(beads * (double)_engine.Score / toBeat)) } };
            text.Children.Add(_closeRow);
        }

        text.Children.Add(Kit.Primary(isLevel && _engine.IsWon ? "Next level" : isLevel ? "Try again" : "Play again", Again));
        if (isLevel)
        {
            text.Children.Add(Kit.Secondary("Home", GoHome));
        }
        else
        {
            text.Children.Add(Kit.Pair(Kit.Secondary("Home", GoHome), Kit.Secondary("Share", () => _ = ShareAsync())));
            if (_games.IsConfigured && IGamesService.BoardFor(_setup.Mode) is { } board)
            {
                text.Children.Add(Kit.Secondary("Leaderboard", async () => await _games.ShowLeaderboardAsync(board)));
            }
        }

        _resultText = text;
        _resultBody = [];
        _result.Children.Clear();
        _result.RowDefinitions = [new RowDefinition(GridLength.Star), new RowDefinition(GridLength.Auto)];
        var table = ArtView.Table();
        _result.Add(table);
        Grid.SetRowSpan(table, 2);
        _result.Add(_resultBody);
        _result.Add(new AdStrip(), 0, 1);
    }

    /// <summary>Upright: picture over text. Sideways: side by side.</summary>
    private void ArrangeResult()
    {
        if (_resultBody is null || _art is null || _resultText is null || _result.Width <= 0)
        {
            return;
        }

        bool landscape = _result.Width > _result.Height;
        if (_closeRow is VerticalStackLayout { Children: [_, View closeBeads] })
        {
            closeBeads.IsVisible = !landscape; // Sideways there is only room for the words.
        }

        _resultBody.Children.Clear();
        _resultBody.RowDefinitions = landscape ? [new RowDefinition(GridLength.Star)] : [new RowDefinition(GridLength.Star), new RowDefinition(GridLength.Auto)];
        _resultBody.ColumnDefinitions = landscape ? [new ColumnDefinition(GridLength.Star), new ColumnDefinition(GridLength.Star)] : [new ColumnDefinition(GridLength.Star)];
        _resultBody.Margin = landscape ? new Thickness(0, 12, 0, 0) : new Thickness(Math.Max(0, (_result.Width - 520) / 2), 16, Math.Max(0, (_result.Width - 520) / 2), 0);
        _resultBody.Add(_art);
        _resultBody.Add(_resultText, landscape ? 1 : 0, landscape ? 0 : 1);
    }

    private void PlayArt()
    {
        if (_settings.ReduceMotion || _art is not { } art || _resultText is not VerticalStackLayout text)
        {
            return;
        }

        var row = text.Children.Concat((_closeRow as VerticalStackLayout)?.Children ?? []).OfType<ArtView>().FirstOrDefault();
        new Animation(v =>
        {
            _artProgress = (float)v;
            art.InvalidateSurface();
            row?.InvalidateSurface();
        }).Commit(_result, "grow", length: 550, finished: (_, _) =>
        {
            _artProgress = 1;
            art.InvalidateSurface();
            row?.InvalidateSurface();
        });
    }

    private void Again()
    {
        if (_setup.Mode == GameMode.Level && _engine.IsWon)
        {
            _level++;
            _bestKey = $"level:{_level}";
        }

        uint seed = (uint)Random.Shared.Next() & Seeds.SeedMask;
        _setup = _setup.Mode switch
        {
            GameMode.Level => Levels.Get(_level, seed).Setup,
            GameMode.Endless or GameMode.Retro97 or GameMode.BankIt => _setup with { Seed = seed },
            _ => _setup, // Daily, weekly and shared boards stay the same for everyone.
        };
        NewGame();
    }

    private async Task ShowRankAsync(Board board)
    {
        // Give Play Games a moment to take the new score before asking for the rank.
        await Task.Delay(1500);
        if (await _games.GetRankTextAsync(board) is { } rank && _state == State.Over && _rank is not null)
        {
            _rank.Text = rank;
            _rank.IsVisible = true;
        }
    }

    private async Task ShareAsync() => await Share.Default.RequestAsync(new ShareTextRequest
    {
        Title = "Share your score",
        Text = $"Beat my {_engine.Score:N0} in The Snake ({ModeName(_setup)}). Play the same board with code {ChallengeCode.Encode(_setup)}",
    });

    private static string ModeName(GameSetup setup) => setup.Mode switch
    {
        GameMode.DailyRun => "Daily Run",
        GameMode.WeeklyArena => "Weekly Arena",
        GameMode.Retro97 => $"Retro 97, {Arenas.RetroName(setup.Variant)}, speed {setup.RetroLevel}",
        GameMode.BankIt => "Bank It",
        GameMode.Challenge => "A friend's board",
        _ => "Endless",
    };

#if ANDROID
    private bool OnKey(GameKey key)
    {
        if (Sheets.IsOpen || _state is State.Paused or State.Over or State.Ending)
        {
            if (key == GameKey.Pause && _state == State.Paused)
            {
                Continue();
                return true;
            }

            return false; // The arrow keys move between buttons here.
        }

        switch (key)
        {
            case GameKey.Up: Steer(Direction.Up); return true;
            case GameKey.Down: Steer(Direction.Down); return true;
            case GameKey.Left: Steer(Direction.Left); return true;
            case GameKey.Right: Steer(Direction.Right); return true;
            case GameKey.Pause: Pause(); return true;
            case GameKey.Select when _setup.Bank: BankPot(); return true;
            default: return false;
        }
    }
#endif
}
