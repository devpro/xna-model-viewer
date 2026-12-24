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

    // makes a whole turn in 40 seconds, slow enough to stay calm
    private const float TurntableSpeed = MathHelper.TwoPi / 40;
    private const float WheelStep = 120;
    private const int Margin = 12;
    private const int PartsWheelRows = 3;

    // hides the message for a model that loads in a moment, because a text that blinks is tiring
    private const float LoadingMessageDelay = 0.3f;

    // leaves the rest of a frame, about 16 ms, to draw the current model
    private static readonly TimeSpan s_loadingBudget = TimeSpan.FromMilliseconds(6);

    // waits for the selection to stop, so that a long list scrolls without loading every model on the way
    private const float LoadDelay = 0.12f;
    private const float RepeatDelay = 0.35f;
    private const float RepeatInterval = 0.06f;

    private readonly ViewerOptions _options;
    private readonly GraphicsDeviceManager _graphics;
    private readonly OrbitCamera _camera = new();
    private readonly AnimationPlayer _player = new();
    private readonly List<string> _messages = [];
    private ViewerSettings _settings = new();

    private Hud _hud = null!;
    private Backdrop _backdrop = null!;
    private LineRenderer _lines = null!;
    private ModelLibrary _library = null!;
    private ModelLoading? _loading;
    private float _loadingTime;
    private ModelScene? _scene;
    private ModelRenderer? _renderer;
    private PartsPanel? _parts;
    private ShapesPanel? _shapeSliders;
    private int? _draggedShape;
    private MoveSet? _moves;
    private string? _movesMessage;
    private List<Move> _clips = [];
    private Matrix[] _nodes = [];
    private float[][] _shapes = [];
    private Task<ReflectionImage> _reflectionImage = null!;
    private ReflectionMap? _reflections;
    private Matrix _world = Matrix.Identity;
    private BoundingBox _bounds;
    private KeyboardState _keyboard;
    private KeyboardState _previousKeyboard;
    private MouseState _previousMouse;
    private int _clip;
    private int _variant;
    private bool _isTurning;
    private bool _hasFileLamps;
    private float _exposure;
    private int _quarterTurns;
    private MaterialChannel _channel;
    private int _updates;
    private bool _isWireframe;
    private bool _hasTextures = true;
    private bool _hasBones;
    private bool _hasGrid = true;
    private bool _hasHelp = true;
    private bool _hasLibrary = true;
    private bool _hasParts;
    private bool _isDragging;
    private bool _isSeeking;
    private bool _isOverTime;
    private bool _isTyping;
    private int _ambience;
    private float _loadDelay;
    private float _repeatDelay;
    private float _frameRepeatDelay;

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

    private int PanelWidth => _hasLibrary && !_library.IsEmpty ? LibraryPanel.Width : 0;

    private int PartsWidth => _hasParts && _parts is not null ? PartsPanel.Width : 0;

    // leaves the bottom of the panel to the shapes
    private int PartsHeight => PanelHeight - (_shapeSliders?.GetHeight(PanelHeight) ?? 0);

    private int PanelHeight => ScreenHeight - KeyHints.GetHeight(GetHints(), ScreenWidth);

    private Ambience Ambience => Ambience.All[_ambience];

    private int TimeBarHeight => _player.Clip is { Duration: > 0 } ? TimeBar.Height : 0;

    private Rectangle TimeBarArea =>
        new(PanelWidth, PanelHeight - TimeBarHeight, Math.Max(1, ScreenWidth - PanelWidth - PartsWidth), TimeBarHeight);

    protected override void LoadContent()
    {
        // prepares the photo beside the first model, so that the window opens at once
        _reflectionImage = Task.Run(() => ReflectionImage.Load(ReflectionMap.ReadPhoto(), LampSet.KeyLamp));
        _hud = new Hud(GraphicsDevice);
        _backdrop = new Backdrop(GraphicsDevice);
        _lines = new LineRenderer(GraphicsDevice);
        // leaves the settings alone in a script, so that a picture is the same on every machine
        if (!_options.IsScripted)
        {
            ApplySettings(ViewerSettings.Load(ViewerSettings.DefaultPath));
        }

        Window.TextInput += (_, args) => Type(args.Character);
        Window.FileDrop += (_, args) => Open(ModelLibrary.Open(args.Files[0]));
        Open(_options.ModelPath is { } path ? ModelLibrary.Open(path) : ModelLibrary.OpenDefault(AppContext.BaseDirectory));
    }

    protected override void UnloadContent()
    {
        _loading?.Dispose();
        _renderer?.Dispose();
        _reflections?.Dispose();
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
        // comes before the input, so that the first click of a script finds the model
        ContinueLoading(elapsed);
        ReadKeys(elapsed);
        ReadMouse();

        LoadSelection(elapsed);
        if (!_isSeeking)
        {
            _player.Advance(elapsed);
        }

        // waits while the mouse holds the model
        if (_isTurning && !(_isDragging && _previousMouse.LeftButton == ButtonState.Pressed))
        {
            _camera.Turn(TurntableSpeed * elapsed, 0);
        }

        Pose();
        _updates++;
        SaveSettings();
        base.Update(gameTime);
    }

    protected override void Draw(GameTime gameTime)
    {
        GraphicsDevice.Clear(Color.Black);
        // draws nothing in a window that has no height
        if (GraphicsDevice.Viewport.Height > 0)
        {
            // comes first, because the graphics card forgets the window when it draws somewhere else
            _renderer?.DrawShadowMap(_nodes, _shapes, _world, _bounds, _parts);
            if (_renderer?.HasGlass(_parts) == true)
            {
                _renderer.BeginPicture();
                _backdrop.Draw(Ambience);
                DrawModel(hasGlass: false);
                _renderer.EndPicture();
            }

            GraphicsDevice.Clear(Color.Black);
            _backdrop.Draw(Ambience);
            DrawModel(hasGlass: true);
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
        _isTyping = false;
        _loadDelay = 0;
        LoadCurrent();
    }

    private void ApplySettings(ViewerSettings settings)
    {
        _settings = settings;
        _ambience = Math.Max(0, Ambience.All.ToList().FindIndex(ambience => ambience.Name == settings.Light));
        _player.Speed = settings.Speed;
        (_hasLibrary, _hasParts, _hasGrid, _hasHelp) = (settings.HasLibrary, settings.HasParts, settings.HasGrid, settings.HasHelp);
    }

    /// <summary>
    /// Writes the settings as soon as one changes, so that nothing is lost when the viewer is stopped.
    /// </summary>
    private void SaveSettings()
    {
        var settings = new ViewerSettings
        {
            Light = Ambience.Name,
            Speed = _player.Speed,
            HasLibrary = _hasLibrary,
            HasParts = _hasParts,
            HasGrid = _hasGrid,
            HasHelp = _hasHelp
        };
        if (!_options.IsScripted && settings != _settings)
        {
            _settings = settings;
            settings.Save(ViewerSettings.DefaultPath);
        }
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
    /// Gets the part of the window that the lists leave to the model.
    /// </summary>
    private Viewport GetModelView()
    {
        var window = GraphicsDevice.Viewport;
        var left = Math.Min(PanelWidth * _hud.Scale, window.Width - 1);
        return new Viewport(left, 0, Math.Max(1, window.Width - left - (PartsWidth * _hud.Scale)), Math.Max(1, window.Height - (TimeBarHeight * _hud.Scale)));
    }

    private void LoadCurrent()
    {
        // keeps the model when the filter finds nothing, so that the screen does not go empty between two letters
        if (_library.Current is null && !_library.IsEmpty)
        {
            return;
        }

        _loading?.Dispose();
        _loading = null;
        if (_library.Current is not { } path)
        {
            Show(null);
            _messages.Add("No model in this folder. Drop a file here.");
            return;
        }

        Window.Title = $"{Path.GetFileName(path)} - {Title}";
        _loading = new ModelLoading(path);
        _loadingTime = 0;
    }

    private void ContinueLoading(float elapsed)
    {
        _loadingTime += elapsed;
        if (_reflections is null)
        {
            if (!_reflectionImage.IsCompleted && !_options.IsScripted)
            {
                return;
            }

            _reflections = new ReflectionMap(GraphicsDevice, _reflectionImage.GetAwaiter().GetResult());
        }

        while (_loading is { } loading)
        {
            try
            {
                if (loading.Advance(GraphicsDevice, _reflections, s_loadingBudget) is { } renderer)
                {
                    _loading = null;
                    if (renderer.Scene.Parts.Count > 0)
                    {
                        Show(renderer);
                    }
                    else
                    {
                        UseMoves(renderer.Scene);
                        renderer.Dispose();
                    }
                }
            }
            catch (ModelLoadException exception)
            {
                Show(null);
                _messages.Add(exception.Message);
                loading.Dispose();
                _loading = null;
            }

            // waits for the model in a script only, so that its picture does not depend on the speed of the disk
            if (!_options.IsScripted)
            {
                return;
            }

            Thread.Sleep(1);
        }
    }

    /// <summary>
    /// Replaces the model on the screen.
    /// </summary>
    private void Show(ModelRenderer? renderer)
    {
        _renderer?.Dispose();
        _renderer = renderer;
        _scene = renderer?.Scene;
        _parts = _scene is null ? null : new PartsPanel(_scene);
        _shapeSliders = _scene is null ? null : new ShapesPanel(_scene);
        _draggedShape = null;
        _quarterTurns = 0;
        SelectVariant(_scene?.FirstVariant ?? 0);
        // starts with the lamps of the viewer for each model, so that no file surprises the eyes
        _hasFileLamps = false;
        _exposure = _scene is null ? 0 : LampSet.FindExposure(_scene);
        _messages.Clear();
        _messages.AddRange(_scene?.Warnings ?? []);
        if (_scene?.Lamps.Count > LampSet.Capacity)
        {
            _messages.Add($"Only {LampSet.Capacity} of the {_scene.Lamps.Count} lamps of the file are shown");
        }

        _messages.AddRange(_renderer?.Warnings ?? []);
        ListClips();
        Pose();
        PlaceModel();
    }

    private void SelectVariant(int index)
    {
        _variant = index;
        if (_scene is { Variants.Count: > 0 } scene)
        {
            _renderer!.Variant = _parts!.Variant = scene.Variants[index];
        }
    }

    private void Pose()
    {
        _nodes = _scene?.Animate(_player.Clip, _player.Time) ?? [];
        _shapes = _scene?.AnimateMorphs(_player.Clip, _player.Time) ?? [];
        _shapeSliders?.Apply(_shapes);
        var visible = _scene?.AnimateVisibility(_player.Clip, _player.Time) ?? [];
        if (_parts is not null)
        {
            _parts.VisibleNodes = visible;
        }

        if (_renderer is not null)
        {
            _renderer.VisibleNodes = visible;
            _renderer.Lamps = _hasFileLamps ? LampSet.FromFile(_scene!, _nodes, visible, _world, _exposure) : LampSet.Studio;
        }

        _renderer?.ChangeMaterials(_player.Clip?.ApplyMaterials(_player.Time) ?? []);
    }

    /// <summary>
    /// Takes a file that only holds animations, and plays them on the model that is on the screen.
    /// </summary>
    private void UseMoves(ModelScene source)
    {
        _moves = MoveSet.From(source);
        _messages.Clear();
        ListClips();
        if (_scene is null)
        {
            _messages.Add($"{source.Name} holds only animations. Open a character to see them.");
        }
    }

    /// <summary>
    /// Lists the animations of the model, then the kept ones, and selects the first of the kept ones.
    /// </summary>
    private void ListClips()
    {
        _clips = [.. _scene?.Clips.Select(clip => new Move(clip.Name, null, new Lazy<AnimationClip>(clip))) ?? []];
        _movesMessage = null;
        _isSeeking = false;
        var first = 0;
        // leaves out a scenery, where nobody expects a move
        if (_moves is { } moves && _scene is { } scene && moves.Name != scene.Name && (scene.BoneCount > 0 || scene.Clips.Count > 0))
        {
            if (MoveTransfer.TryCreate(moves, scene) is { } transfer)
            {
                first = _clips.Count;
                // converts an animation when it is played, because a character can have a hundred of them
                _clips.AddRange(moves.Clips.Select(clip => new Move(clip.Name, moves.Name, new Lazy<AnimationClip>(() => transfer.Convert(clip)))));
            }
            else
            {
                _movesMessage = $"The moves of {moves.Name} are for another kind of skeleton";
            }
        }

        SelectClip(first);
    }

    private void SelectClip(int index)
    {
        _clip = index;
        _player.Play(index < _clips.Count ? _clips[index].Clip.Value : null);
    }

    /// <summary>
    /// Keeps the animations of this model for the next ones, or forgets the kept ones.
    /// </summary>
    private void KeepMoves()
    {
        if (_scene is not { } scene)
        {
            return;
        }

        if (_moves is not null && (_moves.Name == scene.Name || scene.Clips.Count == 0))
        {
            _moves = null;
            ListClips();
        }
        else if (scene.Clips.Count > 0)
        {
            _moves = MoveSet.From(scene);
            ListClips();
        }
    }

    /// <summary>
    /// Adds a character to the filter, as the keyboard of the user writes it.
    /// </summary>
    private void Type(char character)
    {
        if (!_isTyping)
        {
            return;
        }

        var filter = _library.Filter;
        if (character == '\b')
        {
            SetFilter(filter.Length > 0 ? filter[..^1] : "");
        }
        else if (!char.IsControl(character))
        {
            SetFilter(filter + character);
        }
    }

    private void SetFilter(string filter)
    {
        var previous = _library.Current;
        _library.SetFilter(filter);
        if (_library.Current != previous)
        {
            _loadDelay = LoadDelay;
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
            Leave();
        }

        var step = ReadStep(Keys.Up, Keys.Down, elapsed, ref _repeatDelay);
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

        if (_isTyping)
        {
            // leaves the letters to the filter
            _isTyping = !IsPressed(Keys.Enter);
            TypeScript();
            return;
        }

        if (IsPressed(Keys.F) && !_library.IsEmpty)
        {
            (_isTyping, _hasLibrary) = (true, true);
        }

        if (IsPressed(Keys.N))
        {
            _ambience = (_ambience + 1) % Ambience.All.Count;
        }

        if (IsPressed(Keys.K))
        {
            KeepMoves();
        }

        if (IsPressed(Keys.Tab) && _clips.Count > 0)
        {
            var isBackward = _keyboard.IsKeyDown(Keys.LeftShift) || _keyboard.IsKeyDown(Keys.RightShift);
            SelectClip((_clip + (isBackward ? _clips.Count - 1 : 1)) % _clips.Count);
        }

        var frames = ReadStep(Keys.Left, Keys.Right, elapsed, ref _frameRepeatDelay);
        if (frames != 0 && _player.Clip is not null)
        {
            _player.Step(frames);
        }

        if (IsPressed(Keys.S) && _player.Clip is not null)
        {
            var isFaster = _keyboard.IsKeyDown(Keys.LeftShift) || _keyboard.IsKeyDown(Keys.RightShift);
            _player.ChangeSpeed(isFaster ? 1 : -1);
        }

        if (IsPressed(Keys.V) && _scene is { Variants.Count: var variants and > 0 })
        {
            var isBackward = _keyboard.IsKeyDown(Keys.LeftShift) || _keyboard.IsKeyDown(Keys.RightShift);
            SelectVariant((_variant + (isBackward ? variants - 1 : 1)) % variants);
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

        _player.IsPaused ^= IsPressed(Keys.Space);
        _isTurning ^= IsPressed(Keys.O);
        _hasFileLamps ^= IsPressed(Keys.I) && _scene is { Lamps.Count: > 0 };
        _isWireframe ^= IsPressed(Keys.W);
        _hasTextures ^= IsPressed(Keys.T);
        _hasBones ^= IsPressed(Keys.B);
        _hasGrid ^= IsPressed(Keys.G);
        _hasHelp ^= IsPressed(Keys.H);
        _hasLibrary ^= IsPressed(Keys.L);
        _hasParts ^= IsPressed(Keys.P);
        if (IsPressed(Keys.A))
        {
            _parts?.ShowAll();
        }
    }

    /// <summary>
    /// Goes back by one step: clears the filter first, then closes the window.
    /// </summary>
    private void Leave()
    {
        if (_isTyping || _library.Filter.Length > 0)
        {
            _isTyping = false;
            SetFilter("");
        }
        else
        {
            Exit();
        }
    }

    /// <summary>
    /// Writes the letters of a script, which does not go through the keyboard of the system.
    /// </summary>
    private void TypeScript()
    {
        if (_options.IsScripted)
        {
            foreach (var key in _keyboard.GetPressedKeys().Where(key => key is >= Keys.A and <= Keys.Z))
            {
                Type((char)key);
            }
        }
    }

    /// <summary>
    /// Gets the move that two opposite keys ask for: one for a press, then more at a regular pace while the key stays down.
    /// </summary>
    private int ReadStep(Keys backward, Keys forward, float elapsed, ref float delay)
    {
        var step = (_keyboard.IsKeyDown(forward) ? 1 : 0) - (_keyboard.IsKeyDown(backward) ? 1 : 0);
        if (IsPressed(forward) || IsPressed(backward))
        {
            delay = RepeatDelay;
            return step;
        }

        delay -= elapsed;
        if (step == 0 || delay > 0)
        {
            return 0;
        }

        delay = RepeatInterval;
        return step;
    }

    private void ReadMouse()
    {
        var mouse = _options.IsScripted ? ReadScriptedMouse() : Mouse.GetState();
        var move = (mouse.Position - _previousMouse.Position).ToVector2();
        if (_parts is not null)
        {
            _parts.Pointed = null;
            _shapeSliders!.Pointed = null;
        }

        if (IsActive || _options.IsScripted)
        {
            var point = new Point(mouse.X / _hud.Scale, mouse.Y / _hud.Scale);
            var partsPoint = new Point(point.X - (ScreenWidth - PartsWidth), point.Y);
            var isOverLibrary = point.X < PanelWidth;
            var isOverParts = PartsWidth > 0 && partsPoint.X >= 0 && !isOverLibrary;
            var shapesPoint = new Point(partsPoint.X, partsPoint.Y - PartsHeight);
            var shape = isOverParts ? _shapeSliders!.FindRow(shapesPoint, PanelHeight) : null;
            _isOverTime = TimeBarArea.Contains(point);
            var isLeft = mouse.LeftButton == ButtonState.Pressed;
            var isRight = mouse.RightButton == ButtonState.Pressed;
            var wasDown = _previousMouse.LeftButton == ButtonState.Pressed || _previousMouse.RightButton == ButtonState.Pressed;
            if ((isLeft || isRight) && !wasDown)
            {
                var isOverButton = _isOverTime && TimeBar.IsOverButton(point.X - TimeBarArea.X);
                var isOverSpeed = _isOverTime && TimeBar.IsOverSpeed(point.X - TimeBarArea.X, TimeBarArea.Width);
                _isSeeking = isLeft && _isOverTime && !isOverButton && !isOverSpeed;
                if (isLeft && isOverSpeed)
                {
                    _player.ChangeSpeed(TimeBar.FindSpeedChange(point.X - TimeBarArea.X, TimeBarArea.Width));
                }

                _player.IsPaused ^= isLeft && isOverButton;
                // keeps the view still for a click that starts on a list or on the time
                _isDragging = !isOverLibrary && !isOverParts && !_isOverTime;
                _isTyping = isOverLibrary && LibraryPanel.IsOverSearch(point);
                if (isOverLibrary)
                {
                    ClickLibrary(point);
                }
                else if (shape is { } slider)
                {
                    if (isRight)
                    {
                        _shapeSliders!.Release(slider);
                    }
                    else
                    {
                        _draggedShape = slider;
                    }
                }
                else if (isOverParts && _parts!.FindRow(partsPoint, PartsHeight) is { } part)
                {
                    if (isRight)
                    {
                        _parts.Isolate(part);
                    }
                    else
                    {
                        _parts.Toggle(part);
                    }
                }
            }

            // keeps the same slider when the mouse leaves its row
            _draggedShape = isLeft ? _draggedShape : null;
            if (_draggedShape is { } dragged)
            {
                _shapeSliders!.Drag(dragged, partsPoint.X);
            }

            _isSeeking &= isLeft;
            if (_isSeeking)
            {
                _player.Seek(TimeBar.FindPosition(point.X - TimeBarArea.X, TimeBarArea.Width, _player));
            }

            // needs the button down twice, so that the click that activates the window does not turn the view
            if (_isDragging && isLeft && _previousMouse.LeftButton == ButtonState.Pressed)
            {
                _camera.Turn(-move.X * TurnSpeed, -move.Y * TurnSpeed);
            }

            if (_isDragging && isRight && _previousMouse.RightButton == ButtonState.Pressed)
            {
                _camera.Pan(move / GraphicsDevice.Viewport.Height);
            }

            var wheel = (mouse.ScrollWheelValue - _previousMouse.ScrollWheelValue) / WheelStep;
            if (isOverParts)
            {
                var isOverShapes = shapesPoint.Y >= 0;
                if (isOverShapes)
                {
                    _shapeSliders!.Scroll(-Math.Sign(wheel) * PartsWheelRows, PanelHeight);
                }
                else
                {
                    _parts!.Scroll(-Math.Sign(wheel) * PartsWheelRows, PartsHeight);
                }

                _shapeSliders!.Pointed = _draggedShape ?? _shapeSliders.FindRow(shapesPoint, PanelHeight);
                _parts!.Pointed = _parts.FindRow(partsPoint, PartsHeight);
            }
            else if (!isOverLibrary)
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

    private void ClickLibrary(Point point)
    {
        if (LibraryPanel.FindRow(point, _library, PanelHeight) is not { } row)
        {
            return;
        }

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

    private MouseState ReadScriptedMouse()
    {
        var step = _updates - (2 * _options.Press.Count);
        if (step < 0 || _options.Click.Count == 0)
        {
            return new MouseState(-1, -1, 0, ButtonState.Released, ButtonState.Released, ButtonState.Released, ButtonState.Released, ButtonState.Released);
        }

        // releases on odd frames, as the keys do
        var click = _options.Click[Math.Min(step / 2, _options.Click.Count - 1)];
        var isDown = step % 2 == 0 && step / 2 < _options.Click.Count;
        return new MouseState(
            click.Position.X, click.Position.Y, 0,
            isDown && !click.IsRight ? ButtonState.Pressed : ButtonState.Released,
            ButtonState.Released,
            isDown && click.IsRight ? ButtonState.Pressed : ButtonState.Released,
            ButtonState.Released, ButtonState.Released);
    }

    private KeyboardState ReadScript()
    {
        // releases on odd frames, so that the same key can be pressed twice in a row
        return _updates % 2 == 0 && _updates / 2 < _options.Press.Count
            ? new KeyboardState(_options.Press[_updates / 2])
            : new KeyboardState();
    }

    private void DrawModel(bool hasGlass)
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
            _renderer.DrawGround(_bounds, Ambience.Ground, view * projection);
            _lines.DrawGrid(_bounds, Ambience.Text, view, projection);
        }

        _renderer.Draw(_nodes, _world, view, projection, new RenderOptions(_isWireframe, _hasTextures, _channel, Ambience.Light, _parts), hasGlass);
        if (_hasBones && hasGlass)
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

        if (_isTyping)
        {
            yield return new KeyHint("A-Z", "Part of a name");
            yield return new KeyHint("Up/Down", "Model", _keyboard.IsKeyDown(Keys.Up) || _keyboard.IsKeyDown(Keys.Down));
            yield return new KeyHint("Enter", "Done");
            yield return new KeyHint("Esc", "Clear");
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

        if (!_library.IsEmpty)
        {
            yield return new KeyHint("F", "Find");
            yield return new KeyHint("L", "Library", _hasLibrary);
        }

        if (_scene is not null)
        {
            yield return new KeyHint("P", _shapeSliders!.Names.Count > 0 ? "Parts and shapes" : "Parts", _hasParts);
            if (_parts is { HasHidden: true })
            {
                yield return new KeyHint("A", "Show all");
            }

            if (_scene.Variants.Count > 0)
            {
                yield return new KeyHint("V", "Version", _keyboard.IsKeyDown(Keys.V));
            }

            if (_scene.Lamps.Count > 0)
            {
                yield return new KeyHint("I", "Lamps of the file", _hasFileLamps);
            }

            yield return new KeyHint("O", "Turntable", _isTurning);
            yield return new KeyHint("Drag", "Turn");
            yield return new KeyHint("Right drag", "Move");
            yield return new KeyHint("Wheel", "Zoom");
            yield return new KeyHint("R", "Reset", _keyboard.IsKeyDown(Keys.R));
            yield return new KeyHint("U", "Up axis", _quarterTurns > 0);
            yield return new KeyHint("W", "Wireframe", _isWireframe);
            yield return new KeyHint("M", $"View: {_channel}", _channel != MaterialChannel.Material);
            yield return new KeyHint("G", "Ground", _hasGrid);
            if (_scene.Materials.Any(material => material.Images.Any()))
            {
                yield return new KeyHint("T", "Textures", _hasTextures);
            }

            if (_scene.BoneCount > 0)
            {
                yield return new KeyHint("B", "Bones", _hasBones);
            }

            if (_clips.Count > 0)
            {
                yield return new KeyHint("Space", _player.IsPaused ? "Play" : "Pause");
                yield return new KeyHint("Left/Right", "Frame", _keyboard.IsKeyDown(Keys.Left) || _keyboard.IsKeyDown(Keys.Right));
                yield return new KeyHint("S", "Speed", _player.Speed != 1);
            }

            if (_scene.Clips.Count > 0 || _moves is not null)
            {
                yield return new KeyHint("K", _moves is null ? "Keep moves" : $"Moves: {LibraryPanel.Shorten(_moves.Name, 200)}", _moves is not null);
            }

            if (_clips.Count > 1)
            {
                yield return new KeyHint("Tab", "Next", _keyboard.IsKeyDown(Keys.Tab));
            }
        }

        yield return new KeyHint("N", $"Light: {Ambience.Name}");
        yield return new KeyHint("Drop", "Open a file");
        yield return new KeyHint("H", "Hide");
        yield return new KeyHint("Esc", _library.Filter.Length > 0 ? "Clear" : "Quit");
    }

    private void DrawHud()
    {
        _hud.Tint = Ambience.Text;
        _hud.Begin();
        if (PanelWidth > 0)
        {
            LibraryPanel.Draw(_hud, _library, _isTyping, PanelHeight);
        }

        if (PartsWidth > 0)
        {
            _parts!.Draw(_hud, ScreenWidth - PartsWidth, PartsHeight);
            _shapeSliders!.Draw(_hud, ScreenWidth - PartsWidth, PartsHeight, PanelHeight);
        }

        TimeBar.Draw(_hud, _player, TimeBarArea.X, TimeBarArea.Y, TimeBarArea.Width, _isOverTime || _isSeeking);
        var left = PanelWidth + Margin;
        var y = Margin;
        if (_scene is { } scene)
        {
            var size = _bounds.Max - _bounds.Min;
            Write(scene.Name, Color.White);
            Write($"{scene.VertexCount} vertices, {scene.TriangleCount} triangles, {scene.Parts.Count} parts, {scene.BoneCount} bones", Color.LightGray);
            Write($"Size {size.X:G4} x {size.Y:G4} x {size.Z:G4}, ground square {LineRenderer.GetGridStep(_bounds):G4}", Color.LightGray);
            if (scene.Variants.Count > 0)
            {
                Write($"Version: {scene.Variants[_variant].Name} ({_variant + 1}/{scene.Variants.Count})", Color.LightGreen);
            }

            if (_player.Clip is { } clip)
            {
                Write($"{clip.Name} ({_clip + 1}/{_clips.Count}), {clip.KeyTimes.Count} poses in {_clips[_clip].Source ?? "the file"}", Color.LightGreen);
            }
        }

        if (_loading is { } loading && _loadingTime > LoadingMessageDelay)
        {
            Write($"Loading {loading.Name}: {loading.Progress}", Color.LightSkyBlue);
        }

        if (_library.IsLibraryMissing)
        {
            Write("More models: node scripts/download_library.mjs", Color.LightSkyBlue);
        }

        foreach (var message in _messages.Concat(_movesMessage is null ? [] : [_movesMessage]))
        {
            Write(message, Color.Orange);
        }

        KeyHints.Draw(_hud, GetHints(), ScreenWidth, ScreenHeight);
        _hud.End();

        void Write(string text, Color color)
        {
            foreach (var line in Hud.Wrap(text, ScreenWidth - left - PartsWidth - Margin, 2))
            {
                _hud.Text(line, left, y, color);
                y += Hud.LineHeight * 2;
            }
        }
    }

    private void SaveScreenshot(string path)
    {
        var width = GraphicsDevice.PresentationParameters.BackBufferWidth;
        var height = GraphicsDevice.PresentationParameters.BackBufferHeight;
        var pixels = new Color[width * height];
        GraphicsDevice.GetBackBufferData(pixels);
        for (var i = 0; i < pixels.Length; i++)
        {
            // makes the picture opaque as the window is, because the glass and the ground leave their own alpha behind
            pixels[i].A = byte.MaxValue;
        }

        using var texture = new Texture2D(GraphicsDevice, width, height);
        texture.SetData(pixels);
        using var stream = File.Create(path);
        texture.SaveAsPng(stream, width, height);
    }

    /// <summary>
    /// An animation in the list. The source is the file that it comes from, when it is not the one of the model.
    /// </summary>
    private sealed record Move(string Name, string? Source, Lazy<AnimationClip> Clip);
}
