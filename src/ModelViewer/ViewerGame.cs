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

    private readonly ViewerOptions _options;
    private readonly GraphicsDeviceManager _graphics;
    private readonly OrbitCamera _camera = new();
    private readonly List<string> _messages = [];

    private Hud _hud = null!;
    private Backdrop _backdrop = null!;
    private LineRenderer _lines = null!;
    private ModelFolder _folder = null!;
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
    private int _updates;
    private bool _isPaused;
    private bool _isWireframe;
    private bool _hasTextures = true;
    private bool _hasBones;
    private bool _hasGrid = true;
    private bool _hasHelp = true;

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

    private float AspectRatio => GraphicsDevice.Viewport.AspectRatio;

    private AnimationClip? Clip => _scene is { Clips.Count: > 0 } scene ? scene.Clips[_clip] : null;

    protected override void LoadContent()
    {
        _hud = new Hud(GraphicsDevice);
        _backdrop = new Backdrop(GraphicsDevice);
        _lines = new LineRenderer(GraphicsDevice);
        Window.FileDrop += (_, args) => Open(args.Files[0]);
        Open(_options.ModelPath);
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
        ReadKeys();
        if (!_options.IsScripted)
        {
            ReadMouse();
        }

        if (!_isPaused)
        {
            _time += (float)gameTime.ElapsedGameTime.TotalSeconds;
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

    private void Open(string path)
    {
        _folder = ModelFolder.Open(path);
        LoadCurrent();
    }

    private void LoadCurrent()
    {
        _renderer?.Dispose();
        (_scene, _renderer, _nodes) = (null, null, []);
        (_clip, _time, _quarterTurns) = (0, 0, 0);
        _messages.Clear();
        if (_folder.Current is not { } path)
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

    private void ReadKeys()
    {
        if (IsPressed(Keys.Escape))
        {
            Exit();
        }

        if (IsPressed(Keys.Left) || IsPressed(Keys.Right))
        {
            _folder.Move(IsPressed(Keys.Right) ? 1 : -1);
            LoadCurrent();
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

        _isPaused ^= IsPressed(Keys.Space);
        _isWireframe ^= IsPressed(Keys.W);
        _hasTextures ^= IsPressed(Keys.T);
        _hasBones ^= IsPressed(Keys.B);
        _hasGrid ^= IsPressed(Keys.G);
        _hasHelp ^= IsPressed(Keys.H);
    }

    private void ReadMouse()
    {
        var mouse = Mouse.GetState();
        var move = (mouse.Position - _previousMouse.Position).ToVector2();
        if (IsActive)
        {
            // needs the button down twice, so that the click that activates the window does not turn the view
            if (mouse.LeftButton == ButtonState.Pressed && _previousMouse.LeftButton == ButtonState.Pressed)
            {
                _camera.Turn(-move.X * TurnSpeed, -move.Y * TurnSpeed);
            }

            if (mouse.RightButton == ButtonState.Pressed && _previousMouse.RightButton == ButtonState.Pressed)
            {
                _camera.Pan(move / GraphicsDevice.Viewport.Height);
            }

            _camera.Zoom((mouse.ScrollWheelValue - _previousMouse.ScrollWheelValue) / WheelStep);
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

        var view = _camera.View;
        var projection = _camera.CreateProjection(AspectRatio);
        if (_hasGrid)
        {
            _lines.DrawGrid(_bounds, view, projection);
        }

        _renderer.Draw(_nodes, _world, view, projection, _isWireframe, _hasTextures);
        if (_hasBones)
        {
            _lines.DrawSkeleton(_scene, _nodes, _world, view, projection);
        }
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

        if (_folder.Count > 1)
        {
            yield return new KeyHint("<", "Previous", _keyboard.IsKeyDown(Keys.Left));
            yield return new KeyHint(">", "Next model", _keyboard.IsKeyDown(Keys.Right));
        }

        if (_scene is not null)
        {
            yield return new KeyHint("Drag", "Turn");
            yield return new KeyHint("Right drag", "Move");
            yield return new KeyHint("Wheel", "Zoom");
            yield return new KeyHint("R", "Reset view", _keyboard.IsKeyDown(Keys.R));
            yield return new KeyHint("U", "Up axis", _quarterTurns > 0);
            yield return new KeyHint("W", "Wireframe", _isWireframe);
            yield return new KeyHint("G", "Ground", _hasGrid);
            if (_scene.Parts.Any(part => part.Material.Image is not null))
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
        var y = Margin;
        if (_scene is { } scene)
        {
            var size = _bounds.Max - _bounds.Min;
            Write($"{scene.Name} ({_folder.Position}/{_folder.Count})", Color.White);
            Write($"{scene.VertexCount} vertices, {scene.TriangleCount} triangles, {scene.Parts.Count} parts, {scene.BoneCount} bones", Color.LightGray);
            Write($"Size {size.X:G4} x {size.Y:G4} x {size.Z:G4}, ground square {LineRenderer.GetGridStep(_bounds):G4}", Color.LightGray);
            if (Clip is { } clip)
            {
                Write($"{clip.Name} ({_clip + 1}/{scene.Clips.Count}), {clip.Duration:F1} s{(_isPaused ? ", paused" : "")}", Color.LightGreen);
            }
        }

        foreach (var message in _messages)
        {
            foreach (var line in Hud.Wrap(message, (GraphicsDevice.Viewport.Width / _hud.Scale) - (2 * Margin), 2))
            {
                Write(line, Color.Orange);
            }
        }

        KeyHints.Draw(_hud, GetHints(), GraphicsDevice.Viewport.Width / _hud.Scale, GraphicsDevice.Viewport.Height / _hud.Scale);
        _hud.End();

        void Write(string text, Color color)
        {
            _hud.Text(text, Margin, y, color);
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
