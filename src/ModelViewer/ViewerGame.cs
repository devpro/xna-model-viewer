using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Microsoft.Xna.Framework.Input;
using ModelViewer.Drawing;
using ModelViewer.Loading;
using ModelViewer.Scene;

namespace ModelViewer;

/// <summary>
/// Reads the input, and shows one model at a time.
/// </summary>
public sealed class ViewerGame : Game
{
    private const string Title = "Model Viewer";
    private const float TurnSpeed = 0.01f;
    private const float WheelStep = 120;
    private const int Margin = 12;

    // waits for the selection to stop, so that a long list scrolls without loading every model on the way
    private const float LoadDelay = 0.12f;
    private const float RepeatDelay = 0.35f;
    private const float RepeatInterval = 0.06f;

    private readonly ViewerOptions _options;
    private readonly GraphicsDeviceManager _graphics;
    private readonly OrbitCamera _camera = new();
    private readonly List<string> _messages = [];

    private Hud _hud = null!;
    private Backdrop _backdrop = null!;
    private LineRenderer _lines = null!;
    private ModelLibrary _library = null!;
    private ModelScene? _scene;
    private ModelRenderer? _renderer;
    private Matrix[] _nodes = [];
    private Matrix _world = Matrix.Identity;
    private BoundingBox _bounds;
    private KeyboardState _keyboard;
    private KeyboardState _previousKeyboard;
    private MouseState _previousMouse;
    private int _clip;
    private float _time;
    private int _quarterTurns;
    private MaterialChannel _channel;
    private int _updates;
    private bool _isPaused;
    private bool _isWireframe;
    private bool _hasTextures = true;
    private bool _hasBones;
    private bool _hasGrid = true;
    private bool _hasHelp = true;
    private bool _hasLibrary = true;
    private bool _isDragging;
    private float _loadDelay;
    private float _repeatDelay;

    public ViewerGame(ViewerOptions options)
    {
        _options = options;
        _graphics = new GraphicsDeviceManager(this)
        {
            PreferredBackBufferWidth = 1280,
            PreferredBackBufferHeight = 720,
            // allows more than 65535 vertices in a mesh
            GraphicsProfile = GraphicsProfile.HiDef,
            PreferMultiSampling = true
        };
        // asks for four samples, because the default number can be zero, which gives jagged edges
        _graphics.PreparingDeviceSettings += (_, args) =>
            args.GraphicsDeviceInformation.PresentationParameters.MultiSampleCount = 4;
        Window.Title = Title;
        Window.AllowUserResizing = true;
        IsMouseVisible = true;
    }

    private float AspectRatio => GetModelView().AspectRatio;

    private int ScreenWidth => GraphicsDevice.Viewport.Width / _hud.Scale;

    private int ScreenHeight => GraphicsDevice.Viewport.Height / _hud.Scale;

    private int PanelWidth => _hasLibrary && _library.Pack is not null ? LibraryPanel.Width : 0;

    private int PanelHeight => ScreenHeight - KeyHints.GetHeight(GetHints(), ScreenWidth);

    private AnimationClip? Clip => _scene is { Clips.Count: > 0 } scene ? scene.Clips[_clip] : null;

    protected override void LoadContent()
    {
        _hud = new Hud(GraphicsDevice);
        _backdrop = new Backdrop(GraphicsDevice);
        _lines = new LineRenderer(GraphicsDevice);
        Window.FileDrop += (_, args) => Open(ModelLibrary.Open(args.Files[0]));
        Open(_options.ModelPath is { } path ? ModelLibrary.Open(path) : ModelLibrary.OpenDefault(AppContext.BaseDirectory));
    }

    protected override void UnloadContent()
    {
        _renderer?.Dispose();
        _lines.Dispose();
        _backdrop.Dispose();
        _hud.Dispose();
    }

    protected override void Update(GameTime gameTime)
    {
        // stops at the requested frame, because a slow draw is followed by several updates
        if (_options.IsScripted && _updates >= _options.Frames)
        {
            return;
        }

        _previousKeyboard = _keyboard;
        _keyboard = _options.IsScripted ? ReadScript() : Keyboard.GetState();
        var elapsed = (float)gameTime.ElapsedGameTime.TotalSeconds;
        ReadKeys(elapsed);
        if (!_options.IsScripted)
        {
            ReadMouse();
        }

        LoadSelection(elapsed);
        if (!_isPaused)
        {
            _time += elapsed;
        }

        _nodes = _scene?.Animate(Clip, _time) ?? [];
        _updates++;
        base.Update(gameTime);
    }

    protected override void Draw(GameTime gameTime)
    {
        GraphicsDevice.Clear(Color.Black);
        // draws nothing in a window that has no height
        if (GraphicsDevice.Viewport.Height > 0)
        {
            _backdrop.Draw();
            DrawModel();
            DrawHud();
        }

        base.Draw(gameTime);
        if (_options.ScreenshotPath is not null && _updates >= _options.Frames)
        {
            SaveScreenshot(_options.ScreenshotPath);
            Exit();
        }
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            _graphics.Dispose();
        }

        base.Dispose(disposing);
    }

    private static BoundingBox Transform(BoundingBox bounds, Matrix world)
    {
        return BoundingBox.CreateFromPoints(bounds.GetCorners().Select(corner => Vector3.Transform(corner, world)));
    }

    private void Open(ModelLibrary library)
    {
        _library = library;
        _loadDelay = 0;
        LoadCurrent();
    }

    private void LoadSelection(float elapsed)
    {
        if (_loadDelay > 0)
        {
            _loadDelay -= elapsed;
            if (_loadDelay <= 0)
            {
                LoadCurrent();
            }
        }
    }

    /// <summary>
    /// Gets the part of the window that the list leaves to the model.
    /// </summary>
    private Viewport GetModelView()
    {
        var window = GraphicsDevice.Viewport;
        var left = Math.Min(PanelWidth * _hud.Scale, window.Width - 1);
        return new Viewport(left, 0, window.Width - left, window.Height);
    }

    private void LoadCurrent()
    {
        _renderer?.Dispose();
        (_scene, _renderer, _nodes) = (null, null, []);
        (_clip, _time, _quarterTurns) = (0, 0, 0);
        _messages.Clear();
        if (_library.Current is not { } path)
        {
            _messages.Add("No model in this folder. Drop a file here.");
            return;
        }

        Window.Title = $"{Path.GetFileName(path)} - {Title}";
        try
        {
            _scene = ModelImporter.Load(path);
            _renderer = new ModelRenderer(GraphicsDevice, _scene);
            _messages.AddRange(_scene.Warnings);
            _messages.AddRange(_renderer.Warnings);
            _nodes = _scene.Animate(Clip, 0);
            PlaceModel();
        }
        catch (Exception exception) when (exception is ModelLoadException or IOException or UnauthorizedAccessException)
        {
            _messages.Add(exception.Message);
        }
    }

    private void PlaceModel()
    {
        if (_scene is not null)
        {
            _world = Matrix.CreateRotationX(-MathHelper.PiOver2 * _quarterTurns);
            _bounds = Transform(_scene.Bounds, _world);
            _camera.Frame(_bounds, AspectRatio);
        }
    }

    private bool IsPressed(Keys key)
    {
        return _keyboard.IsKeyDown(key) && _previousKeyboard.IsKeyUp(key);
    }

    private void ReadKeys(float elapsed)
    {
        if (IsPressed(Keys.Escape))
        {
            Exit();
        }

        var step = ReadStep(elapsed);
        if (step != 0)
        {
            _library.Move(step);
            _loadDelay = LoadDelay;
        }

        if (IsPressed(Keys.PageUp) || IsPressed(Keys.PageDown))
        {
            _library.MovePack(IsPressed(Keys.PageDown) ? 1 : -1);
            _loadDelay = LoadDelay;
        }

        if (IsPressed(Keys.Tab) && _scene is { Clips.Count: > 0 })
        {
            _clip = (_clip + 1) % _scene.Clips.Count;
            _time = 0;
        }

        if (IsPressed(Keys.U))
        {
            _quarterTurns = (_quarterTurns + 1) % 4;
            PlaceModel();
        }

        if (IsPressed(Keys.R))
        {
            PlaceModel();
        }

        if (IsPressed(Keys.M))
        {
            _channel = (MaterialChannel)(((int)_channel + 1) % Enum.GetValues<MaterialChannel>().Length);
        }

        _isPaused ^= IsPressed(Keys.Space);
        _isWireframe ^= IsPressed(Keys.W);
        _hasTextures ^= IsPressed(Keys.T);
        _hasBones ^= IsPressed(Keys.B);
        _hasGrid ^= IsPressed(Keys.G);
        _hasHelp ^= IsPressed(Keys.H);
        _hasLibrary ^= IsPressed(Keys.L);
    }

    /// <summary>
    /// Gets the move in the list: one for a press, then more at a regular pace while the key stays down.
    /// </summary>
    private int ReadStep(float elapsed)
    {
        var step = 0;
        step += _keyboard.IsKeyDown(Keys.Down) || _keyboard.IsKeyDown(Keys.Right) ? 1 : 0;
        step -= _keyboard.IsKeyDown(Keys.Up) || _keyboard.IsKeyDown(Keys.Left) ? 1 : 0;
        if (IsPressed(Keys.Down) || IsPressed(Keys.Right) || IsPressed(Keys.Up) || IsPressed(Keys.Left))
        {
            _repeatDelay = RepeatDelay;
            return step;
        }

        _repeatDelay -= elapsed;
        if (step == 0 || _repeatDelay > 0)
        {
            return 0;
        }

        _repeatDelay = RepeatInterval;
        return step;
    }

    private void ReadMouse()
    {
        var mouse = Mouse.GetState();
        var move = (mouse.Position - _previousMouse.Position).ToVector2();
        if (IsActive)
        {
            var point = new Point(mouse.X / _hud.Scale, mouse.Y / _hud.Scale);
            var isOverPanel = point.X < PanelWidth;
            var isDown = mouse.LeftButton == ButtonState.Pressed || mouse.RightButton == ButtonState.Pressed;
            var wasDown = _previousMouse.LeftButton == ButtonState.Pressed || _previousMouse.RightButton == ButtonState.Pressed;
            if (isDown && !wasDown)
            {
                // keeps the view still for a click that starts on the list
                _isDragging = !isOverPanel;
                if (isOverPanel && LibraryPanel.FindRow(point, _library, PanelHeight) is { } row)
                {
                    if (row.IsPack)
                    {
                        _library.SelectPack(row.Index);
                    }
                    else
                    {
                        _library.Select(row.Index);
                    }

                    _loadDelay = LoadDelay;
                }
            }

            // needs the button down twice, so that the click that activates the window does not turn the view
            if (_isDragging && mouse.LeftButton == ButtonState.Pressed && _previousMouse.LeftButton == ButtonState.Pressed)
            {
                _camera.Turn(-move.X * TurnSpeed, -move.Y * TurnSpeed);
            }

            if (_isDragging && mouse.RightButton == ButtonState.Pressed && _previousMouse.RightButton == ButtonState.Pressed)
            {
                _camera.Pan(move / GraphicsDevice.Viewport.Height);
            }

            var wheel = (mouse.ScrollWheelValue - _previousMouse.ScrollWheelValue) / WheelStep;
            if (!isOverPanel)
            {
                _camera.Zoom(wheel);
            }
            else if (wheel != 0)
            {
                if (LibraryPanel.FindRow(point, _library, PanelHeight) is { IsPack: true })
                {
                    _library.MovePack(-Math.Sign(wheel));
                }
                else
                {
                    _library.Move(-Math.Sign(wheel));
                }

                _loadDelay = LoadDelay;
            }
        }

        _previousMouse = mouse;
    }

    private KeyboardState ReadScript()
    {
        // releases on odd frames, so that the same key can be pressed twice in a row
        return _updates % 2 == 0 && _updates / 2 < _options.Press.Count
            ? new KeyboardState(_options.Press[_updates / 2])
            : new KeyboardState();
    }

    private void DrawModel()
    {
        if (_scene is null || _renderer is null)
        {
            return;
        }

        var window = GraphicsDevice.Viewport;
        var view = _camera.View;
        var projection = _camera.CreateProjection(AspectRatio);
        GraphicsDevice.Viewport = GetModelView();
        if (_hasGrid)
        {
            _lines.DrawGrid(_bounds, view, projection);
        }

        _renderer.Draw(_nodes, _world, view, projection, new RenderOptions(_isWireframe, _hasTextures, _channel));
        if (_hasBones)
        {
            _lines.DrawSkeleton(_scene, _nodes, _world, view, projection);
        }

        GraphicsDevice.Viewport = window;
    }

    /// <summary>
    /// Lists the keys that act on this model, so that no hint leads to nothing.
    /// </summary>
    private IEnumerable<KeyHint> GetHints()
    {
        if (!_hasHelp)
        {
            yield return new KeyHint("H", "Help");
            yield break;
        }

        if (_library.Pack is { Files.Count: > 1 })
        {
            yield return new KeyHint("Up/Down", "Model", _keyboard.IsKeyDown(Keys.Up) || _keyboard.IsKeyDown(Keys.Down));
        }

        if (_library.Packs.Count > 1)
        {
            yield return new KeyHint("PgUp/PgDn", "Pack", _keyboard.IsKeyDown(Keys.PageUp) || _keyboard.IsKeyDown(Keys.PageDown));
        }

        if (_library.Pack is not null)
        {
            yield return new KeyHint("L", "Library", _hasLibrary);
        }

        if (_scene is not null)
        {
            yield return new KeyHint("Drag", "Turn");
            yield return new KeyHint("Right drag", "Move");
            yield return new KeyHint("Wheel", "Zoom");
            yield return new KeyHint("R", "Reset view", _keyboard.IsKeyDown(Keys.R));
            yield return new KeyHint("U", "Up axis", _quarterTurns > 0);
            yield return new KeyHint("W", "Wireframe", _isWireframe);
            yield return new KeyHint("M", $"View: {_channel}", _channel != MaterialChannel.Material);
            yield return new KeyHint("G", "Ground", _hasGrid);
            if (_scene.Parts.Any(part => part.Material.Images.Any()))
            {
                yield return new KeyHint("T", "Textures", _hasTextures);
            }

            if (_scene.BoneCount > 0)
            {
                yield return new KeyHint("B", "Bones", _hasBones);
            }

            if (_scene.Clips.Count > 0)
            {
                yield return new KeyHint("Space", "Pause", _isPaused);
            }

            if (_scene.Clips.Count > 1)
            {
                yield return new KeyHint("Tab", "Next animation", _keyboard.IsKeyDown(Keys.Tab));
            }
        }

        yield return new KeyHint("Drop a file", "Open");
        yield return new KeyHint("H", "Hide help");
        yield return new KeyHint("Esc", "Quit");
    }

    private void DrawHud()
    {
        _hud.Begin();
        if (PanelWidth > 0)
        {
            LibraryPanel.Draw(_hud, _library, PanelHeight);
        }

        var left = PanelWidth + Margin;
        var y = Margin;
        if (_scene is { } scene)
        {
            var size = _bounds.Max - _bounds.Min;
            Write(scene.Name, Color.White);
            Write($"{scene.VertexCount} vertices, {scene.TriangleCount} triangles, {scene.Parts.Count} parts, {scene.BoneCount} bones", Color.LightGray);
            Write($"Size {size.X:G4} x {size.Y:G4} x {size.Z:G4}, ground square {LineRenderer.GetGridStep(_bounds):G4}", Color.LightGray);
            if (Clip is { } clip)
            {
                Write($"{clip.Name} ({_clip + 1}/{scene.Clips.Count}), {clip.Duration:F1} s{(_isPaused ? ", paused" : "")}", Color.LightGreen);
            }
        }

        if (_library.IsLibraryMissing)
        {
            Write("More models: node scripts/download_library.mjs", Color.LightSkyBlue);
        }

        foreach (var message in _messages)
        {
            foreach (var line in Hud.Wrap(message, ScreenWidth - left - Margin, 2))
            {
                Write(line, Color.Orange);
            }
        }

        KeyHints.Draw(_hud, GetHints(), ScreenWidth, ScreenHeight);
        _hud.End();

        void Write(string text, Color color)
        {
            _hud.Text(text, left, y, color);
            y += Hud.LineHeight * 2;
        }
    }

    private void SaveScreenshot(string path)
    {
        var width = GraphicsDevice.PresentationParameters.BackBufferWidth;
        var height = GraphicsDevice.PresentationParameters.BackBufferHeight;
        var pixels = new Color[width * height];
        GraphicsDevice.GetBackBufferData(pixels);
        using var texture = new Texture2D(GraphicsDevice, width, height);
        texture.SetData(pixels);
        using var stream = File.Create(path);
        texture.SaveAsPng(stream, width, height);
    }
}
