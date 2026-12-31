using System.Diagnostics;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Showroom.Drawing;
using Showroom.Halls;
using Showroom.Lighting;
using Showroom.Loading;
using Showroom.Worlds;

namespace Showroom;

/// <summary>
/// Reads the input, and shows one hall at a time.
/// </summary>
public sealed class ShowroomGame : Game
{
    private const float DesignHeight = 1080;
    private const string WaitForLight = "The light of this hall is being computed. It takes a minute or two, and only the first time.";
    private const float PanelWidth = 470;
    private const float PanelMargin = 28;
    private const float FastWalk = 4;
    private const int VolumeStep = 10;
    private const float ScriptedStep = 1 / 60f;

    // leaves the rest of a frame to the window, so that it still answers while a hall comes in
    private static readonly TimeSpan s_prepareBudget = TimeSpan.FromMilliseconds(12);

    private readonly ShowroomOptions _options;
    private readonly GraphicsDeviceManager _graphics;
    private readonly Controls _controls = new();
    private readonly FlyCamera _camera = new();
    private readonly TextPanel _panel = new();
    private readonly TextPanel _keys = new();
    private readonly TextPanel _menuPanel = new();
    private readonly Sounds _sounds;
    private readonly Stopwatch _watch = new();
    private readonly string _folder = FindFolder();

    private ShowroomSettings _settings;
    private Quality _quality = Quality.All[1];
    private SpriteBatch _sprites = null!;
    private Texture2D _pixel = null!;
    private PostEffects _effects = null!;
    private RenderTarget2D? _target;
    private Task<LoadedWorld>? _loading;
    private WorldRenderer? _renderer;
    private string _message = "";
    private bool _isReady;
    private float _time;
    private float _appear;
    private int _hall;
    private int _track;
    private int _playing = -1;
    private int _menu;
    private int _frames;
    private bool _hasMenu;
    private bool _isHidden;

    public ShowroomGame(ShowroomOptions options)
    {
        _options = options;
        _settings = options.IsScripted ? new ShowroomSettings { IsFullScreen = false } : ShowroomSettings.Load(ShowroomSettings.DefaultPath);
        _sounds = new Sounds(options.IsScripted);
        _isHidden = options.IsHidden;
        _graphics = new GraphicsDeviceManager(this)
        {
            GraphicsProfile = GraphicsProfile.HiDef,
            PreferredBackBufferWidth = 1600,
            PreferredBackBufferHeight = 900,
            HardwareModeSwitch = false,
            // follows the screen at its own speed, such as 120 or 144 Hz
            SynchronizeWithVerticalRetrace = !options.IsScripted
        };
        IsFixedTimeStep = false;
        IsMouseVisible = true;
        Window.AllowUserResizing = true;
        Window.Title = "Showroom";
    }

    private Hall Hall => HallList.All[_hall];

    private IReadOnlyList<Shot> Shots => _options.Poses.Count > 0 ? _options.Poses
        : _renderer?.World is { IsFilm: true } film ? [.. film.Shots, .. Hall.Shots]
        : [.. Hall.Shots, .. _renderer?.World.Shots ?? []];

    protected override void Initialize()
    {
        base.Initialize();
        if (_settings.IsFullScreen)
        {
            SetFullScreen(true);
        }
    }

    protected override void LoadContent()
    {
        _sprites = new SpriteBatch(GraphicsDevice);
        _pixel = new Texture2D(GraphicsDevice, 1, 1);
        _pixel.SetData([Color.White]);
        _effects = new PostEffects(GraphicsDevice);
        _quality = (_options.Quality ?? _settings.Quality) is { } name ? Quality.Find(name) : Quality.Suggest(GraphicsAdapter.DefaultAdapter.Description ?? "");
        (_sounds.MusicVolume, _sounds.SoundVolume) = (_settings.Music / 100f, _settings.Sound / 100f);
        Open((_options.Hall is { } number ? number - 1 : _settings.Hall) % HallList.All.Count);
    }

    protected override void Update(GameTime gameTime)
    {
        // forgets a long pause, or the camera would jump after it
        var seconds = _options.IsScripted ? ScriptedStep : Math.Min(0.1f, (float)gameTime.ElapsedGameTime.TotalSeconds);
        Prepare();
        if (!_options.IsScripted)
        {
            _controls.Update(seconds, IsActive);
            _controls.Commands.ForEach(Run);
        }

        if (_isReady)
        {
            if (_options.IsScripted && _frames < _options.Press.Count)
            {
                Run(Controls.GetCommand(_options.Press[_frames]));
            }

            var canMove = !_hasMenu;
            _camera.Update(seconds, canMove ? _controls.Move : Vector3.Zero, canMove ? _controls.Turn : Vector2.Zero, _renderer!.World.WalkSpeed * (_controls.IsFast ? FastWalk : 1), _time + seconds);
            _time += seconds;
            _appear = Math.Min(1, _appear + (seconds * 0.8f));
            _renderer.Update(_time);
            _frames++;
        }

        _sounds.Update(seconds);
        base.Update(gameTime);
    }

    protected override void Draw(GameTime gameTime)
    {
        var size = _options.Size ?? new Point(GraphicsDevice.PresentationParameters.BackBufferWidth, GraphicsDevice.PresentationParameters.BackBufferHeight);
        if (_options.IsScripted && _target is null)
        {
            _target = new RenderTarget2D(GraphicsDevice, size.X, size.Y, false, SurfaceFormat.Color, DepthFormat.None, 0, RenderTargetUsage.PreserveContents);
        }

        if (_isReady)
        {
            DrawHall(size);
        }
        else
        {
            GraphicsDevice.SetRenderTarget(_target);
            GraphicsDevice.Clear(new Color(10, 12, 16));
        }

        DrawText(size);
        GraphicsDevice.SetRenderTarget(null);
        base.Draw(gameTime);
        if (_options.IsScripted && (_message.Length > 0 || (_isReady && _frames >= _options.Frames)))
        {
            Finish();
        }

        if (_isReady && _frames == 10)
        {
            _watch.Restart();
        }
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            _renderer?.Dispose();
            _sounds.Dispose();
            _panel.Dispose();
            _keys.Dispose();
            _menuPanel.Dispose();
            _graphics.Dispose();
        }

        base.Dispose(disposing);
    }

    /// <summary>
    /// Finds the folder that the download script fills, from the place of the program up.
    /// </summary>
    private static string FindFolder()
    {
        foreach (var start in new[] { Environment.CurrentDirectory, AppContext.BaseDirectory })
        {
            for (var folder = new DirectoryInfo(start); folder is not null; folder = folder.Parent)
            {
                // looks for the script too, because the folder of the source code has nearly the same name
                if (Directory.Exists(Path.Combine(folder.FullName, "showroom")) && File.Exists(Path.Combine(folder.FullName, "scripts", "download_showroom.mjs")))
                {
                    return Path.Combine(folder.FullName, "showroom");
                }
            }
        }

        return Path.Combine(Environment.CurrentDirectory, "showroom");
    }

    private void Open(int hall)
    {
        _renderer?.Dispose();
        (_renderer, _isReady, _message, _hall, _track, _playing) = (null, false, "", ((hall % HallList.All.Count) + HallList.All.Count) % HallList.All.Count, 0, -1);
        _sounds.Clear();
        var root = Hall.GetFolder(_folder);
        if (!Directory.Exists(root))
        {
            _loading = null;
            _message = $"The files of {Hall.Game} are not here yet. Run this command in the repository, then start again: node scripts/download_showroom.mjs";
            return;
        }

        var (load, largest) = (Hall.Load, _quality.LargestImage);
        _loading = Task.Run(() => LoadedWorld.Load(() => load(root), largest));
    }

    private void Prepare()
    {
        if (_loading is { IsFaulted: true })
        {
            Console.Error.WriteLine(_loading.Exception);
            _message = $"This hall cannot be read: {_loading.Exception!.InnerException?.Message}";
            _loading = null;
        }

        if (_loading is { IsCompletedSuccessfully: true } loaded)
        {
            _renderer = new WorldRenderer(GraphicsDevice, loaded.Result, _quality);
            _loading = null;
        }

        if (_renderer is null || _isReady || !_renderer.Prepare(_options.IsScripted ? TimeSpan.FromMinutes(1) : s_prepareBudget))
        {
            return;
        }

        // gives back the memory of the last hall now, when a short stop is not seen
        GC.Collect();
        (_isReady, _time, _appear, _frames) = (true, _options.IsScripted ? 5 : 0, _options.IsScripted ? 1 : 0, 0);
        _camera.StartTour(Shots, _options.IsScripted ? Math.Max(0, _options.Shot - 1) : 0, _time);
        if (Hall.Tracks.Count > 0)
        {
            Play(0);
        }
    }

    private void Run(Command command)
    {
        if (_hasMenu)
        {
            RunMenu(command);
            return;
        }

        switch (command)
        {
            case Command.NextHall:
                ChangeHall(1);
                break;
            case Command.PreviousHall:
                ChangeHall(-1);
                break;
            case Command.Up when Hall.Tracks.Count > 0:
                _track = (_track + Hall.Tracks.Count - 1) % Hall.Tracks.Count;
                break;
            case Command.Down when Hall.Tracks.Count > 0:
                _track = (_track + 1) % Hall.Tracks.Count;
                break;
            case Command.Accept when Hall.Tracks.Count > 0:
                Play(_track);
                break;
            case Command.Left when _isReady:
                _camera.StartTour(Shots, _camera.Shot - 1, _time);
                break;
            case Command.Right when _isReady:
                _camera.StartTour(Shots, _camera.Shot + 1, _time);
                break;
            case Command.Tour when _isReady:
                _camera.StartTour(Shots, _camera.Shot, _time);
                break;
            case Command.Hide:
                _isHidden = !_isHidden;
                break;
            case Command.Viewer:
                OpenViewer();
                break;
            case Command.Menu:
                (_hasMenu, _menu) = (true, 0);
                break;
            case Command.FullScreen:
                ToggleFullScreen();
                break;
        }
    }

    private void RunMenu(Command command)
    {
        const int Count = 6;
        var step = command switch { Command.Left => -1, Command.Right or Command.Accept => 1, _ => 0 };
        switch (command)
        {
            case Command.Menu or Command.Back:
                _hasMenu = false;
                return;
            case Command.Up:
                _menu = (_menu + Count - 1) % Count;
                return;
            case Command.Down:
                _menu = (_menu + 1) % Count;
                return;
        }

        if (step == 0)
        {
            return;
        }

        switch (_menu)
        {
            case 0 when command == Command.Accept:
                _hasMenu = false;
                break;
            case 1:
                var index = Quality.All.ToList().IndexOf(_quality);
                _quality = Quality.All[(index + step + Quality.All.Count) % Quality.All.Count];
                Save(_settings with { Quality = _quality.Name });
                Open(_hall);
                break;
            case 2:
                ToggleFullScreen();
                break;
            case 3:
                Save(_settings with { Music = Math.Clamp(_settings.Music + (step * VolumeStep), 0, 100) });
                break;
            case 4:
                Save(_settings with { Sound = Math.Clamp(_settings.Sound + (step * VolumeStep), 0, 100) });
                break;
            case 5 when command == Command.Accept:
                Exit();
                break;
        }

        (_sounds.MusicVolume, _sounds.SoundVolume) = (_settings.Music / 100f, _settings.Sound / 100f);
    }

    private void ChangeHall(int step)
    {
        Open(_hall + step);
        Save(_settings with { Hall = _hall });
    }

    private void Save(ShowroomSettings settings)
    {
        _settings = settings;
        if (!_options.IsScripted)
        {
            settings.Save(ShowroomSettings.DefaultPath);
        }
    }

    private void Play(int track)
    {
        var path = Path.Combine(Hall.GetFolder(_folder), Hall.Tracks[track].File);
        if (Hall.Tracks[track].IsMusic)
        {
            _playing = track;
            _sounds.PlayMusic(path);
        }
        else
        {
            _sounds.PlaySound(path);
        }
    }

    private void OpenViewer()
    {
        var program = Path.Combine(AppContext.BaseDirectory, OperatingSystem.IsWindows() ? "ModelViewer.exe" : "ModelViewer");
        if (Hall.Models is not { } models || !File.Exists(program) || _options.IsScripted)
        {
            return;
        }

        // leaves the full screen, or the viewer would open behind it
        if (_graphics.IsFullScreen)
        {
            ToggleFullScreen();
        }

        using var viewer = Process.Start(new ProcessStartInfo(program) { ArgumentList = { Path.GetFullPath(Path.Combine(Hall.GetFolder(_folder), models)) } });
    }

    private void ToggleFullScreen()
    {
        SetFullScreen(!_graphics.IsFullScreen);
        Save(_settings with { IsFullScreen = _graphics.IsFullScreen });
    }

    private void SetFullScreen(bool isFull)
    {
        var screen = GraphicsAdapter.DefaultAdapter.CurrentDisplayMode;
        (_graphics.PreferredBackBufferWidth, _graphics.PreferredBackBufferHeight) = isFull ? (screen.Width, screen.Height) : (1600, 900);
        _graphics.IsFullScreen = isFull;
        _graphics.ApplyChanges();
    }

    private void DrawHall(Point size)
    {
        var aspect = size.X / (float)size.Y;
        var view = _camera.View;
        _renderer!.DrawShadows(view, aspect);
        _effects.Begin(size.X, size.Y, _quality);
        _renderer.Draw(view, aspect);
        var zoom = MathF.Tan(WorldRenderer.FieldOfView / 2);
        var fade = _options.IsScripted ? 1 : _camera.Fade * MathHelper.SmoothStep(0, 1, _appear);
        _effects.End(_renderer.World.Mood, view, _renderer.GetProjection(aspect), zoom * aspect, zoom, fade, _quality.HasShade, _target);
    }

    private void DrawText(Point size)
    {
        var scale = size.Y / DesignHeight;
        _panel.Update(GraphicsDevice, _isHidden ? [] : GetHallLines(), PanelWidth, scale);
        _keys.Update(GraphicsDevice, _isHidden ? [] : GetKeyLines(), PanelWidth, scale);
        _menuPanel.Update(GraphicsDevice, _hasMenu ? GetMenuLines() : [], 560, scale);
        GraphicsDevice.SetRenderTarget(_target);
        _sprites.Begin(blendState: BlendState.AlphaBlend);
        var margin = (int)(PanelMargin * scale);
        if (_panel.Texture is { } panel)
        {
            _sprites.Draw(panel, new Vector2(margin, margin), Color.White);
        }

        if (_keys.Texture is { } keys)
        {
            _sprites.Draw(keys, new Vector2(margin, size.Y - margin - keys.Height), Color.White);
        }

        if (!_isReady && _message.Length == 0)
        {
            // counts the reading as the first half, because it says nothing about how far it is
            var progress = _renderer is null ? 0 : _renderer.Progress;
            var (width, height) = ((int)(420 * scale), (int)(6 * scale));
            var place = new Rectangle((size.X / 2) + (int)(PanelWidth * scale / 2) - (width / 2), size.Y / 2, width, height);
            _sprites.Draw(_pixel, place, new Color(38, 44, 56));
            _sprites.Draw(_pixel, new Rectangle(place.X, place.Y, (int)(width * (0.05f + (progress * 0.95f))), height), new Color(240, 196, 120));
        }

        if (_menuPanel.Texture is { } menu)
        {
            _sprites.Draw(menu, new Vector2((size.X - menu.Width) / 2, (size.Y - menu.Height) / 2), Color.White);
        }

        _sprites.End();
    }

    private List<PanelLine> GetHallLines()
    {
        List<PanelLine> lines =
        [
            new(LineKind.Subtitle, $"Hall {_hall + 1} of {HallList.All.Count}"), new(LineKind.Title, Hall.Title), new(LineKind.Subtitle, Hall.Game), new(LineKind.Space),
            new(LineKind.Text, _message.Length > 0 ? _message : !_isReady && LightFile.IsWorking ? WaitForLight : Hall.About), new(LineKind.Space),
            new(LineKind.Heading, $"A game it could become: {Hall.IdeaTitle}"), new(LineKind.Text, Hall.Idea), new(LineKind.Space)
        ];
        if (Hall.Tracks.Count > 0)
        {
            lines.Add(new(LineKind.Heading, "Listen"));
            lines.AddRange(Hall.Tracks.Select((track, i) => new PanelLine(i == _track ? LineKind.Chosen : LineKind.Item, track.Name, i == _playing ? "playing" : track.IsMusic ? "music" : "sound")));
            lines.Add(new(LineKind.Space));
        }

        lines.Add(new(LineKind.Small, Hall.Credits));
        lines.Add(new(LineKind.Small, $"Licence: {Hall.Licence}"));
        return lines;
    }

    private List<PanelLine> GetKeyLines()
    {
        var isPad = _controls.IsPad;
        List<PanelLine> lines =
        [
            new(LineKind.Item, "Next or last hall", isPad ? "RB, LB" : "Page Down, Page Up"),
            new(LineKind.Item, "Next view", isPad ? "D-pad right" : "Right"), new(LineKind.Item, "Fly", isPad ? "sticks, RT, LT" : "WASD or ZQSD, mouse button")
        ];
        if (Hall.Tracks.Count > 0)
        {
            lines.Insert(1, new(LineKind.Item, "Choose and play a sound", isPad ? "D-pad, A" : "Up, Down, Enter"));
        }

        if (_camera.IsFree)
        {
            lines.Add(new(LineKind.Item, "Back to the tour", isPad ? "Y" : "T"));
        }

        if (Hall.Models is not null)
        {
            lines.Add(new(LineKind.Item, "Models in the viewer", isPad ? "View" : "V"));
        }

        lines.Add(new(LineKind.Item, "Hide this text", isPad ? "X" : "H"));
        lines.Add(new(LineKind.Item, "Menu", isPad ? "Start" : "Escape"));
        return lines;
    }

    private List<PanelLine> GetMenuLines()
    {
        (string Name, string Value)[] items =
            [("Go on", ""), ("Picture", _quality.Name), ("Full screen", _graphics.IsFullScreen ? "yes" : "no"), ("Music", $"{_settings.Music} %"), ("Sounds", $"{_settings.Sound} %"), ("Quit", "")];
        return
        [
            new(LineKind.Title, "Menu"), new(LineKind.Space), .. items.Select((item, i) => new PanelLine(i == _menu ? LineKind.Chosen : LineKind.Item, item.Name, item.Value)), new(LineKind.Space),
            new(LineKind.Small, _controls.IsPad ? "D-pad to choose and change, A to accept, B to close" : "Arrows to choose and change, Enter to accept, Escape to close")
        ];
    }

    private void Finish()
    {
        var milliseconds = _watch.Elapsed.TotalMilliseconds / Math.Max(1, _frames - 10);
        Console.WriteLine($"{Hall.Title}, view {_camera.Shot + 1}: {milliseconds:0.0} ms for a picture, {_renderer?.DrawCount} draws, {_renderer?.TriangleCount / 1000} thousand triangles, {_renderer?.World.Lamps.Count} lamps, {_renderer?.World.Actors.Count} actors. {_message}");
        var pixels = new Color[_target!.Width * _target.Height];
        _target.GetData(pixels);
        for (var i = 0; i < pixels.Length; i++)
        {
            pixels[i].A = byte.MaxValue;
        }

        _target.SetData(pixels);
        // numbers the files when one launch takes a picture of every view
        var isAll = _options.Shot == 0;
        var path = _options.ScreenshotPath!;
        path = isAll ? Path.Combine(Path.GetDirectoryName(path) ?? "", $"{Path.GetFileNameWithoutExtension(path)}-{_camera.Shot + 1}.png") : path;
        using (var stream = File.Create(path))
        {
            _target.SaveAsPng(stream, _target.Width, _target.Height);
        }

        if (isAll && _isReady && _camera.Shot + 1 < Shots.Count)
        {
            _camera.StartTour(Shots, _camera.Shot + 1, _time);
            _frames = 0;
            return;
        }

        Exit();
    }
}
