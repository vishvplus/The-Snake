using Microsoft.Maui.Controls.Shapes;
using SkiaSharp;
using TheSnake.Controls;
using TheSnake.Core;
using TheSnake.Core.Battle;
using TheSnake.Rendering;
using TheSnake.Services;
using TheSnake.Ui;
#if ANDROID
using TheSnake.Platforms.Android;
#endif

namespace TheSnake.Views;

/// <summary>
/// Nearby Battle. One phone hosts and runs the only <see cref="BattleEngine"/>; up to three others
/// join over Nearby Connections, send their turns and draw the state the host sends every tick.
/// </summary>
public sealed class BattlePage : ToyPage
{
    private enum Mode
    {
        Choose,
        Hosting,
        Browsing,
        Joining,
        Waiting,
        Countdown,
        Playing,
        Results,
    }

    private sealed record Player(string Name, string? EndpointId);

    private const int CountdownMs = 3000;

    private readonly INearbyService _nearby = ServiceHelper.Get<INearbyService>();
    private readonly AppSettings _settings = ServiceHelper.Get<AppSettings>();
    private readonly Feedback _feedback = ServiceHelper.Get<Feedback>();
    private readonly IFrameTicker _ticker = ServiceHelper.Get<IFrameTicker>();
    private readonly BattleScene _scene = new();
    private readonly SceneView _view = new();
    private readonly Steering _steering;
    private readonly Dictionary<string, string> _foundHosts = [];

    // Host side.
    private readonly List<Player> _players = [];
    private BattleEngine? _engine;

    // Player side.
    private string? _hostEndpoint;
    private List<string> _names = [];

    private Mode _mode = Mode.Choose;
    private bool _isHost;
    private int _myIndex;
    private double _accumulatorMs;
    private double _sinceStateMs;
    private double _countdownLeftMs;
    private double _lastFrameMs = -1;
    private bool _warned;
    private SKImage? _still;

    // Lobby.
    private readonly Grid _lobby = new() { RowDefinitions = { new RowDefinition(GridLength.Auto), new RowDefinition(GridLength.Star) } };
    private readonly Label _status = Kit.Body("");
    private readonly Entry _name = new() { MaxLength = 12, Placeholder = "Player", FontSize = 17 };
    private readonly Grid _choose;
    private readonly Label _listTitle = Kit.Heading("");
    private readonly VerticalStackLayout _list = new() { Spacing = 10 };
    private readonly Label _listHint = Kit.Body("");
    private readonly ToyButton _start;
    private readonly ToyButton _cancel;

    // Match.
    private readonly Grid _play = new() { IsVisible = false };
    private readonly Grid _header = new() { HorizontalOptions = LayoutOptions.Start, VerticalOptions = LayoutOptions.Start, Padding = new Thickness(16, 8), RowSpacing = 2 };
    private readonly Label _timer = Kit.Heading("");
    private readonly HorizontalStackLayout _strip = new() { Spacing = 14, HorizontalOptions = LayoutOptions.Center };
    private readonly Label _countdown = Kit.Title("");
    private readonly Grid _results = new() { IsVisible = false, BackgroundColor = Colors.Black.WithAlpha(0.45f) };
    private readonly Label _resultTitle = Kit.Title("");
    private readonly VerticalStackLayout _resultList = new() { Spacing = 8 };
    private readonly ToyButton _rematch;
    private readonly Label _waiting = Kit.Body("Waiting for the host to start a rematch");

    public BattlePage()
    {
        _steering = new Steering(_view, () => _scene.Layout);
        _steering.Turned += Steer;
        _steering.HeldChanged += () =>
        {
            _scene.Held = _steering.Held;
            Draw();
        };

        // Lobby.
        var title = Kit.Title("Nearby Battle");
        title.VerticalOptions = LayoutOptions.Center;
        var top = new Grid { ColumnDefinitions = { new ColumnDefinition(GridLength.Auto), new ColumnDefinition(GridLength.Star) }, ColumnSpacing = 14, Padding = new Thickness(20, 12, 20, 0) };
        top.Add(Kit.Icon("Back", Icons.Back, Leave));
        top.Add(title, 1);
        _name.Text = Preferences.Default.Get("battle.name", "");
        var nameBox = new Border { Content = _name, Padding = new Thickness(12, 0), StrokeThickness = 0, StrokeShape = new RoundRectangle { CornerRadius = 12 } };
        nameBox.SetDynamicResource(BackgroundColorProperty, "Chosen");
        _choose = Kit.Pair(Kit.Primary("Create", Host), new ToyButton("Join", main: false, Join, height: 62, fontSize: 21));
        _start = Kit.Primary("Start battle", StartMatch);
        _cancel = Kit.Secondary("Cancel", Reset);
        var body = new VerticalStackLayout
        {
            Spacing = 14,
            Children =
            {
                _status,
                Kit.Panel(new VerticalStackLayout { Spacing = 8, Children = { Kit.Strong("Your name"), nameBox, Kit.Body("Two to four phones in the same room. It works without internet, over Bluetooth and Wi Fi. The walls close in after 45 seconds.") } }),
                _choose, _listTitle, _list, _listHint, _start, _cancel,
            },
        };
        _lobby.Add(top);
        _lobby.Add(new ScrollView { Content = body }, 0, 1);

        // Match.
        _header.RowDefinitions = [new RowDefinition(GridLength.Auto), new RowDefinition(GridLength.Auto)];
        _timer.HorizontalOptions = LayoutOptions.Center;
        _timer.VerticalOptions = LayoutOptions.Center;
        var leave = Kit.Icon("Leave", Icons.Back, Leave);
        leave.HorizontalOptions = LayoutOptions.Start;
        _header.Add(leave);
        _header.Add(_timer);
        _header.Add(_strip, 0, 1);
        _countdown.FontSize = 84;
        _countdown.HorizontalOptions = LayoutOptions.Start;
        _countdown.VerticalOptions = LayoutOptions.Start;
        _countdown.HorizontalTextAlignment = _countdown.VerticalTextAlignment = TextAlignment.Center;
        _countdown.InputTransparent = true;
        _countdown.IsVisible = false;
        _rematch = Kit.Primary("Rematch", StartMatch);
        _resultTitle.HorizontalTextAlignment = _waiting.HorizontalTextAlignment = TextAlignment.Center;
        var card = new Border
        {
            Padding = 20,
            StrokeThickness = 0,
            StrokeShape = new RoundRectangle { CornerRadius = 24 },
            VerticalOptions = LayoutOptions.Center,
            Content = new VerticalStackLayout { Spacing = 14, Children = { _resultTitle, _resultList, _rematch, _waiting, Kit.Secondary("Leave", Leave) } },
        };
        card.SetDynamicResource(BackgroundColorProperty, "SurfaceRaised");
        _results.Children.Add(new ScrollView { Content = card });
        _play.Children.Add(_view);
        _play.Children.Add(_header);
        _play.Children.Add(_countdown);
        _play.Children.Add(_results);
        Layer.Children.Add(_lobby);
        Layer.Children.Add(_play);

        (body.Padding, body.MaximumWidthRequest) = (new Thickness(20, 12, 20, 20), 600);
        (card.Margin, card.MaximumWidthRequest) = (20, 440);
        _view.SizeChanged += (_, _) => Arrange();
        SetMode(Mode.Choose);
    }

    private void Arrange()
    {
        float w = (float)_view.Width, h = (float)_view.Height, d = SceneView.Density;
        if (w <= 0 || h <= 0)
        {
            return;
        }

        _scene.Look = ThemeManager.Current;
        _scene.ReduceMotion = _settings.ReduceMotion;
        _scene.Resize(w, h, d, _settings.Controls == ControlScheme.DPad, _settings.LeftHand);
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

        var l = _scene.Layout;
        _header.Margin = new Thickness(l.HudX, 0, 0, 0);
        _header.WidthRequest = l.HudWidth;
        _countdown.Margin = new Thickness(l.BoardX, l.BoardY, 0, 0);
        _countdown.WidthRequest = l.BoardWidth;
        _countdown.HeightRequest = l.BoardHeight;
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

    private void OnCameBack(object? sender, EventArgs e) => MainThread.BeginInvokeOnMainThread(Draw);

    private string MyName => BattleWire.CleanName(_name.Text);

    protected override void OnAppearing()
    {
        base.OnAppearing();
        _nearby.HostFound += OnHostFound;
        _nearby.HostLost += OnHostLost;
        _nearby.Connected += OnConnected;
        _nearby.Disconnected += OnDisconnected;
        _nearby.Received += OnReceived;
#if ANDROID
        KeyInput.Handler = OnKey;
#endif
        App.CameBack += OnCameBack;
    }

    protected override void OnDisappearing()
    {
        base.OnDisappearing();
        App.CameBack -= OnCameBack;
        _nearby.HostFound -= OnHostFound;
        _nearby.HostLost -= OnHostLost;
        _nearby.Connected -= OnConnected;
        _nearby.Disconnected -= OnDisconnected;
        _nearby.Received -= OnReceived;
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

        Leave();
        return true;
    }

    // Lobby -------------------------------------------------------------------------------------------

    private async Task<bool> EnsureReadyAsync()
    {
        if (!_nearby.IsSupported)
        {
            await Dialogs.AlertAsync("Not available", "Nearby Battle needs Google Play services on this phone.");
            return false;
        }

        if (!await _nearby.EnsurePermissionsAsync())
        {
            await Dialogs.AlertAsync("Permission needed", "Nearby Battle uses Bluetooth and Wi Fi to find phones in the same room. Allow nearby devices (and location on older Android versions) in the permission prompt, then try again.");
            return false;
        }

        Preferences.Default.Set("battle.name", MyName);
        return true;
    }

    private async void Host()
    {
        if (!await EnsureReadyAsync())
        {
            return;
        }

        _isHost = true;
        _players.Clear();
        _players.Add(new Player(MyName, null));
        if (!await _nearby.StartHostingAsync(MyName))
        {
            await Dialogs.AlertAsync("Could not create the battle", "Turn on Bluetooth, Wi Fi and location, then try again.");
            return;
        }

        SetMode(Mode.Hosting);
    }

    private async void Join()
    {
        if (!await EnsureReadyAsync())
        {
            return;
        }

        _isHost = false;
        _foundHosts.Clear();
        if (!await _nearby.StartBrowsingAsync())
        {
            await Dialogs.AlertAsync("Could not search", "Turn on Bluetooth, Wi Fi and location, then try again.");
            return;
        }

        SetMode(Mode.Browsing);
    }

    private void OnHostFound(object? sender, (string EndpointId, string Name) host)
    {
        _foundHosts[host.EndpointId] = host.Name;
        if (_mode == Mode.Browsing)
        {
            RefreshLobby();
        }
    }

    private void OnHostLost(object? sender, string endpointId)
    {
        _foundHosts.Remove(endpointId);
        if (_mode == Mode.Browsing)
        {
            RefreshLobby();
        }
    }

    private async void JoinHost(string endpointId)
    {
        SetMode(Mode.Joining);
        if (!await _nearby.JoinAsync(endpointId, MyName))
        {
            await Dialogs.AlertAsync("Could not join", "That battle is no longer available, or it is full.");
            SetMode(Mode.Browsing);
        }
    }

    private void OnConnected(object? sender, (string EndpointId, string Name) link)
    {
        if (_isHost)
        {
            if (_mode != Mode.Hosting || _players.Count >= BattleEngine.MaxPlayers)
            {
                _nearby.Disconnect(link.EndpointId);
                return;
            }

            _players.Add(new Player(BattleWire.CleanName(link.Name), link.EndpointId));
            _feedback.Play(Sfx.Click);
            BroadcastLobby();
            RefreshLobby();
        }
        else if (_mode == Mode.Joining)
        {
            _hostEndpoint = link.EndpointId;
            _nearby.StopLooking();
            _nearby.Send(link.EndpointId, BattleWire.Hello(MyName));
            SetMode(Mode.Waiting);
        }
    }

    private void OnDisconnected(object? sender, string endpointId)
    {
        if (_isHost)
        {
            int index = _players.FindIndex(p => p.EndpointId == endpointId);
            if (index < 0)
            {
                return;
            }

            if (_mode is Mode.Countdown or Mode.Playing && _engine is not null)
            {
                // Their snake turns grey and stops; the match goes on.
                _engine.Drop(index);
                _players[index] = _players[index] with { EndpointId = null, Name = _players[index].Name + " (left)" };
                RefreshStrip();
            }
            else
            {
                _players.RemoveAt(index);
                BroadcastLobby();
                RefreshLobby();
            }
        }
        else if (endpointId == _hostEndpoint)
        {
            HostLeft();
        }
    }

    private void OnReceived(object? sender, (string EndpointId, byte[] Data) packet)
    {
        if (BattleWire.Read(packet.Data) is not { } message)
        {
            return;
        }

        if (_isHost)
        {
            int index = _players.FindIndex(p => p.EndpointId == packet.EndpointId);
            if (index < 0)
            {
                return;
            }

            switch (message.Type)
            {
                case MessageType.Hello when _mode == Mode.Hosting:
                    _players[index] = _players[index] with { Name = message.Name };
                    BroadcastLobby();
                    RefreshLobby();
                    break;
                case MessageType.Turn when _mode == Mode.Playing:
                    _engine?.QueueTurn(index, message.Turn);
                    break;
                case MessageType.Bye:
                    OnDisconnected(this, packet.EndpointId);
                    _nearby.Disconnect(packet.EndpointId);
                    break;
            }

            return;
        }

        if (packet.EndpointId != _hostEndpoint)
        {
            return;
        }

        switch (message.Type)
        {
            case MessageType.Lobby:
                _names = [.. message.Players ?? []];
                _myIndex = message.YourIndex;
                RefreshLobby();
                break;
            case MessageType.Start:
                _names = [.. message.Players ?? []];
                _myIndex = message.YourIndex;
                _scene.Snapshot = null;
                BeginCountdown();
                break;
            case MessageType.State when message.State is { } state:
                _scene.Snapshot = state;
                _scene.LocalHeading = null;
                _sinceStateMs = 0;
                if (state.Status == BattleStatus.Over && _mode != Mode.Results)
                {
                    ShowResults(state);
                }

                RefreshStrip();
                break;
            case MessageType.Bye:
                HostLeft();
                break;
        }
    }

    private void BroadcastLobby()
    {
        var names = _players.Select(p => p.Name).ToList();
        for (int i = 1; i < _players.Count; i++)
        {
            if (_players[i].EndpointId is { } ep)
            {
                _nearby.Send(ep, BattleWire.Lobby(names, i));
            }
        }
    }

    private async void HostLeft()
    {
        _ticker.Stop();
        _nearby.Stop();
        _hostEndpoint = null;
        if (_mode is Mode.Countdown or Mode.Playing)
        {
            await Dialogs.AlertAsync("Host left", "The host closed the battle, so the match has ended.");
        }

        Reset();
    }

    // Match -------------------------------------------------------------------------------------------

    private void StartMatch()
    {
        if (!_isHost)
        {
            return;
        }

        // Players who left during the last match are not in the rematch.
        var stillHere = _players.Where((p, i) => i == 0 || p.EndpointId is not null).ToList();
        _players.Clear();
        _players.AddRange(stillHere);
        if (_players.Count < 2)
        {
            _ = Dialogs.AlertAsync("Need another player", "Wait for at least one more phone to join.");
            SetMode(Mode.Hosting);
            return;
        }

        _nearby.StopLooking();
        uint seed = (uint)Random.Shared.Next() & Seeds.SeedMask;
        _engine = new BattleEngine(_players.Count, seed);
        _names = _players.Select(p => p.Name).ToList();
        _myIndex = 0;
        var state = BattleWire.State(BattleSnapshot.From(_engine));
        for (int i = 1; i < _players.Count; i++)
        {
            if (_players[i].EndpointId is { } ep)
            {
                _nearby.Send(ep, BattleWire.Start(seed, _names, i));
                _nearby.Send(ep, state);
            }
        }

        _scene.Snapshot = BattleSnapshot.From(_engine);
        BeginCountdown();
    }

    private void BeginCountdown()
    {
        _scene.LocalPlayer = _myIndex;
        _scene.LocalHeading = null;
        _accumulatorMs = 0;
        _sinceStateMs = 0;
        _countdownLeftMs = CountdownMs;
        _results.IsVisible = false;
        _countdown.Text = "3";
        _countdown.IsVisible = true;
        SetMode(Mode.Countdown);
        _lastFrameMs = -1;
        _ticker.Start(OnFrame);
    }

    private void OnFrame(double nowMs)
    {
        double dt = _lastFrameMs < 0 ? 0 : Math.Clamp(nowMs - _lastFrameMs, 0, 100);
        _lastFrameMs = nowMs;

        if (_mode == Mode.Countdown)
        {
            _countdownLeftMs -= dt;
            string text = Math.Max(1, (int)Math.Ceiling(_countdownLeftMs / 1000)).ToString();
            if (text != _countdown.Text)
            {
                _countdown.Text = text;
                _feedback.Play(Sfx.Click);
            }

            if (_countdownLeftMs <= 0)
            {
                _countdown.IsVisible = false;
                SetMode(Mode.Playing);
            }
        }
        else if (_mode == Mode.Playing && _isHost && _engine is not null)
        {
            _accumulatorMs += dt;
            while (_accumulatorMs >= BattleEngine.TickMs && _engine.Status == BattleStatus.Running)
            {
                _accumulatorMs -= BattleEngine.TickMs;
                int lengthBefore = _engine.Snakes[0].Length;
                _engine.Tick();
                if (_engine.Snakes[0].Length > lengthBefore)
                {
                    _feedback.Play(Sfx.Eat);
                }

                var snapshot = BattleSnapshot.From(_engine);
                _scene.Snapshot = snapshot;
                _nearby.SendToAll(_players.Skip(1).Where(p => p.EndpointId is not null).Select(p => p.EndpointId!).ToList(), BattleWire.State(snapshot));
                RefreshStrip();
            }

            _scene.LocalHeading = _engine.Snakes[0].Alive ? _engine.Snakes[0].NextHeading : null;
            _scene.Slide = (float)(_accumulatorMs / BattleEngine.TickMs);
            if (_engine.Status == BattleStatus.Over)
            {
                ShowResults(BattleSnapshot.From(_engine));
            }
        }
        else if (_mode == Mode.Playing)
        {
            _sinceStateMs += dt;
            _scene.Slide = (float)(_sinceStateMs / BattleEngine.TickMs);
        }

        if (_scene.Snapshot is { } s)
        {
            var closing = _mode == Mode.Playing ? s.ClosingInMs : null;
            _timer.Text = closing is { } ms ? $"Walls in {(int)Math.Ceiling(ms / 1000.0)}" : TimeSpan.FromMilliseconds(s.RemainingMs).ToString(@"m\:ss");
            if (closing is not null && !_warned)
            {
                _feedback.Play(Sfx.Critter);
                _feedback.Buzz(40);
            }

            _warned = closing is not null;
            if (s.Rings != _scene.StillRings)
            {
                Arrange();
            }
        }

        Draw();
    }

    private void ShowResults(BattleSnapshot state)
    {
        SetMode(Mode.Results);
        _ticker.Stop();
        Draw();

        bool won = state.Winner == _myIndex;
        _resultTitle.Text = state.Winner < 0 ? "A draw" : won ? "You win" : $"{NameOf(state.Winner)} wins";
        _feedback.Play(won ? Sfx.Win : Sfx.Death);
        _feedback.Buzz(won ? 40 : 200);

        _resultList.Children.Clear();
        var order = state.Snakes.Select((s, i) => (s, i))
            .OrderByDescending(x => x.i == state.Winner)
            .ThenByDescending(x => x.s.Alive)
            .ThenByDescending(x => x.s.Body.Count);
        foreach (var (snake, i) in order)
        {
            string stats = snake.Alive ? $"length {snake.Body.Count}, {Hits(snake.Kills)}" : snake.Dropped ? "left" : $"out, {Hits(snake.Kills)}";
            _resultList.Children.Add(PlayerRow(i, NameOf(i) + (i == _myIndex ? " (you)" : ""), stats));
        }

        _rematch.IsVisible = _isHost;
        _waiting.IsVisible = !_isHost;
        _results.IsVisible = true;
    }

    private static string Hits(int count) => count == 1 ? "1 knockout" : $"{count} knockouts";

    private string NameOf(int index) => index >= 0 && index < _names.Count ? _names[index] : $"Player {index + 1}";

    // Input -------------------------------------------------------------------------------------------

    private void Steer(Direction screenDirection)
    {
        if (_mode != Mode.Playing || _scene.Snapshot is not { } s || _myIndex >= s.Snakes.Count || !s.Snakes[_myIndex].Alive)
        {
            return;
        }

        var direction = _scene.Layout.Landscape ? screenDirection.FromLandscapeScreen() : screenDirection;
        if (_isHost)
        {
            _engine?.QueueTurn(0, direction);
            return;
        }

        var current = _scene.LocalHeading ?? s.Snakes[_myIndex].Heading;
        if (direction == current || direction == current.Opposite())
        {
            return;
        }

        _scene.LocalHeading = direction;
        if (_hostEndpoint is { } host)
        {
            _nearby.Send(host, BattleWire.Turn(direction));
        }

        Draw();
    }

#if ANDROID
    private bool OnKey(GameKey key)
    {
        switch (key)
        {
            case GameKey.Up: Steer(Direction.Up); return true;
            case GameKey.Down: Steer(Direction.Down); return true;
            case GameKey.Left: Steer(Direction.Left); return true;
            case GameKey.Right: Steer(Direction.Right); return true;
            default: return false;
        }
    }
#endif

    // Screen state -----------------------------------------------------------------------------------

    private void SetMode(Mode mode)
    {
        _mode = mode;
        bool lobby = mode is Mode.Choose or Mode.Hosting or Mode.Browsing or Mode.Joining or Mode.Waiting;
        _lobby.IsVisible = lobby;
        _play.IsVisible = !lobby;
        _choose.IsVisible = mode == Mode.Choose;
        _name.IsEnabled = mode == Mode.Choose;
        _cancel.IsVisible = mode is Mode.Hosting or Mode.Browsing or Mode.Joining or Mode.Waiting;
        _status.Text = mode switch
        {
            Mode.Choose => "Create a battle on one phone, join it from the others",
            Mode.Hosting => "Waiting for players to join",
            Mode.Browsing => "Looking for battles nearby",
            Mode.Joining => "Connecting",
            Mode.Waiting => "Joined. Waiting for the host to start",
            Mode.Countdown => "Get ready",
            Mode.Playing => "Last snake alive wins",
            _ => "Match over",
        };

        if (lobby)
        {
            RefreshLobby();
        }
        else
        {
            RefreshStrip();
        }
    }

    private void RefreshLobby()
    {
        _list.Children.Clear();
        _listTitle.IsVisible = _mode != Mode.Choose;
        _listHint.IsVisible = false;
        _start.IsVisible = false;

        switch (_mode)
        {
            case Mode.Hosting:
                _listTitle.Text = $"Players ({_players.Count} of {BattleEngine.MaxPlayers})";
                for (int i = 0; i < _players.Count; i++)
                {
                    _list.Children.Add(PlayerRow(i, _players[i].Name, i == 0 ? "host, you" : "joined"));
                }

                _listHint.Text = "Other phones open Nearby Battle and tap Join.";
                _listHint.IsVisible = true;
                _start.IsVisible = true;
                _start.CanPress = _players.Count >= 2;
                break;

            case Mode.Browsing:
                _listTitle.Text = "Battles nearby";
                foreach (var (endpoint, name) in _foundHosts)
                {
                    var join = Kit.Secondary($"Join {name}'s battle", () => JoinHost(endpoint));
                    _list.Children.Add(join);
                }

                _listHint.Text = _foundHosts.Count == 0 ? "Searching. Make sure your friend has tapped Create and has the same version of the game." : "Tap a battle to join.";
                _listHint.IsVisible = true;
                break;

            case Mode.Joining:
                _listTitle.Text = "Connecting";
                _listHint.Text = "Hold on, linking the phones.";
                _listHint.IsVisible = true;
                break;

            case Mode.Waiting:
                _listTitle.Text = _names.Count > 0 ? $"Players ({_names.Count} of {BattleEngine.MaxPlayers})" : "Joined";
                for (int i = 0; i < _names.Count; i++)
                {
                    _list.Children.Add(PlayerRow(i, _names[i], i == 0 ? "host" : i == _myIndex ? "you" : "joined"));
                }

                _listHint.Text = "The host starts the battle.";
                _listHint.IsVisible = true;
                break;
        }
    }

    /// <summary>A few beads in the player's paint, their name, and a note.</summary>
    private static Grid PlayerRow(int index, string name, string note)
    {
        var row = new Grid { ColumnDefinitions = { new ColumnDefinition(GridLength.Auto), new ColumnDefinition(GridLength.Star), new ColumnDefinition(GridLength.Auto) }, ColumnSpacing = 12 };
        var label = Kit.Strong(name);
        label.LineBreakMode = LineBreakMode.TailTruncation;
        row.Add(Beads(index, 4));
        row.Add(label, 1);
        row.Add(Kit.Body(note), 2);
        return row;
    }

    private static ArtView Beads(int player, int count) => new((c, toys, _, _, h) => BattleScene.DrawSample(c, toys, player, count, h))
    {
        WidthRequest = count * 13 + 2,
        HeightRequest = 22,
        VerticalOptions = LayoutOptions.Center,
    };

    private void RefreshStrip()
    {
        // The strip changes when somebody grows or drops out, not every tick.
        var snapshot = _scene.Snapshot;
        string now = string.Join("|", _names.Select((n, i) => snapshot is not null && i < snapshot.Snakes.Count ? $"{n}{snapshot.Snakes[i].Alive}{snapshot.Snakes[i].Body.Count}" : n));
        if (now == _stripNow)
        {
            return;
        }

        _stripNow = now;
        _strip.Children.Clear();
        for (int i = 0; i < _names.Count; i++)
        {
            var state = snapshot is not null && i < snapshot.Snakes.Count ? snapshot.Snakes[i] : null;
            string status = state is null ? "" : state.Alive ? $" {state.Body.Count}" : state.Dropped ? " left" : " out";
            var label = Kit.Strong((i == _myIndex ? "You" : _names.Count > 2 && NameOf(i).Length > 6 ? NameOf(i)[..6] : NameOf(i)) + status);
            label.FontSize = 16;
            _strip.Children.Add(new HorizontalStackLayout { Spacing = 5, Opacity = state is { Alive: false } ? 0.55 : 1, Children = { Beads(i, 2), label } });
        }
    }

    private string _stripNow = "";

    private void Reset()
    {
        _ticker.Stop();
        _nearby.Stop();
        _players.Clear();
        _foundHosts.Clear();
        _names.Clear();
        _engine = null;
        _hostEndpoint = null;
        _isHost = false;
        _scene.Snapshot = null;
        _results.IsVisible = false;
        _countdown.IsVisible = false;
        SetMode(Mode.Choose);
    }

    private async void Leave()
    {
        if (_mode is Mode.Countdown or Mode.Playing &&
            !await Dialogs.ConfirmAsync("Leave the battle?", _isHost ? "You are the host, so the match ends for everyone." : "Your snake will stop and stay on the board.", "Leave"))
        {
            return;
        }

        var bye = BattleWire.Bye();
        if (_isHost)
        {
            _nearby.SendToAll(_players.Skip(1).Where(p => p.EndpointId is not null).Select(p => p.EndpointId!).ToList(), bye);
        }
        else if (_hostEndpoint is { } host)
        {
            _nearby.Send(host, bye);
        }

        // Give the goodbye a moment to leave before the links close.
        await Task.Delay(150);
        Reset();
        await Navigation.PopAsync(animated: false);
    }
}
