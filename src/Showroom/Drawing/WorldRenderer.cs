using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Microsoft.Xna.Framework.Graphics.PackedVector;
using ModelViewer.Drawing;
using ModelViewer.Scene;
using Showroom.Lighting;
using Showroom.Worlds;

namespace Showroom.Drawing;

/// <summary>
/// Holds a hall on the graphics card, and draws it with Scene.fx.
/// </summary>
public sealed class WorldRenderer : IDisposable
{
    public const float FieldOfView = 0.95f;

    private const float NearPlane = 0.1f;
    private const float SmallestShadow = 4;

    // is about two points of a large screen, seen from this many times its size
    private const float SmallestAngle = 0.0011f;

    private static readonly VertexDeclaration s_places = new(
        new VertexElement(0, VertexElementFormat.Vector4, VertexElementUsage.TextureCoordinate, 2), new VertexElement(16, VertexElementFormat.Vector4, VertexElementUsage.TextureCoordinate, 3),
        new VertexElement(32, VertexElementFormat.Vector4, VertexElementUsage.TextureCoordinate, 4), new VertexElement(48, VertexElementFormat.Vector4, VertexElementUsage.TextureCoordinate, 5));

    private static readonly VertexDeclaration s_halos = new(
        new VertexElement(0, VertexElementFormat.Vector4, VertexElementUsage.TextureCoordinate, 2), new VertexElement(16, VertexElementFormat.Vector4, VertexElementUsage.TextureCoordinate, 3));

    private static readonly VertexDeclaration s_corners = new(new VertexElement(0, VertexElementFormat.Vector2, VertexElementUsage.Position, 0));

    // puts the images of a sky around the eye: top, east, west, south, north
    // mirrors two of the sides, because most skies show one image on all four, whose borders do not meet
    public static readonly (Vector3 Center, Vector3 Right, Vector3 Down)[] Sides =
    [
        (Vector3.Up, Vector3.Right, Vector3.Forward), (Vector3.Right, Vector3.Backward, Vector3.Down), (Vector3.Left, Vector3.Forward, Vector3.Down),
        (Vector3.Forward, Vector3.Left, Vector3.Down), (Vector3.Backward, Vector3.Right, Vector3.Down)
    ];

    // keeps the distance that is already in the alpha, because the later effects read it
    private readonly BlendState _clear = new()
    {
        ColorSourceBlend = Blend.SourceAlpha,
        ColorDestinationBlend = Blend.InverseSourceAlpha,
        AlphaSourceBlend = Blend.Zero,
        AlphaDestinationBlend = Blend.One
    };

    private readonly BlendState _light = new()
    {
        ColorSourceBlend = Blend.SourceAlpha,
        ColorDestinationBlend = Blend.One,
        AlphaSourceBlend = Blend.Zero,
        AlphaDestinationBlend = Blend.One
    };

    private readonly BlendState _halo = new()
    {
        ColorSourceBlend = Blend.One,
        ColorDestinationBlend = Blend.One,
        AlphaSourceBlend = Blend.Zero,
        AlphaDestinationBlend = Blend.One
    };

    private readonly GraphicsDevice _device;
    private readonly LoadedWorld _loaded;
    private readonly World _world;
    private readonly Quality _quality;
    private readonly Effect _effect;
    private readonly SpriteBatch _sprites;
    private readonly Texture2D _white;
    private readonly Texture2D _flat;
    private readonly Texture2D _grid;
    private readonly Texture2D _lamps;
    private readonly Texture2D _chance;
    private readonly Texture2D? _room;
    private readonly float _roomLight;
    private LampGrid _lampGrid;
    private readonly RenderTarget2D _shadowMap;
    private readonly Dictionary<ModelImage, Texture2D> _textures = new(ReferenceEqualityComparer.Instance);
    private readonly Dictionary<object, (VertexBuffer Vertices, IndexBuffer Indices)> _shapes = new(ReferenceEqualityComparer.Instance);
    private readonly List<Still> _stills = [];
    private readonly List<Moving> _movings = [];
    private readonly List<Skinned> _skinned = [];
    private readonly Queue<Action> _work = new();
    private readonly int _workCount;
    private readonly SunShadows _shadows = new();
    private readonly VertexBuffer _haloCorners;
    private readonly VertexBuffer? _haloPlaces;
    private readonly int _haloCount;
    private readonly IndexBuffer _haloIndices;
    private Matrix[] _places = [];
    private DynamicVertexBuffer? _movingPlaces;
    private float _time;
    private Vector3 _eye;

    public WorldRenderer(GraphicsDevice device, LoadedWorld loaded, Quality quality)
    {
        (_device, _loaded, _world, _quality) = (device, loaded, loaded.World, quality);
        _effect = new Effect(device, PostEffects.ReadShader("Scene.mgfxo"));
        _sprites = new SpriteBatch(device);
        _white = CreatePixel(Color.White);
        _flat = CreatePixel(new Color(128, 128, 255));
        _shadowMap = new RenderTarget2D(device, quality.ShadowSize * SunShadows.Count, quality.ShadowSize, false, SurfaceFormat.Single, DepthFormat.Depth24);
        _lampGrid = new LampGrid(_world.Lamps);
        _grid = new Texture2D(device, LampGrid.Size * LampGrid.LampsPerCell, LampGrid.Size, false, SurfaceFormat.Single);
        _lamps = new Texture2D(device, 3, Math.Max(1, _lampGrid.Lamps.Count), false, SurfaceFormat.Vector4);
        UploadLamps();

        var random = new Random(1);
        _chance = new Texture2D(device, 256, 256, false, SurfaceFormat.Single);
        _chance.SetData<float>([.. Enumerable.Range(0, 256 * 256).Select(_ => random.NextSingle())]);

        if (_world.Around is { } around)
        {
            _roomLight = MathF.Max(around.GetBrightness() * 0.5f, 1e-4f);
            var (pixels, width, height) = around.Stack();
            _room = new Texture2D(device, width, height, false, SurfaceFormat.HalfVector4);
            _room.SetData<HalfVector4>([.. pixels.Select(pixel => new HalfVector4(new Vector4(pixel, 1)))]);
        }

        Vector4[] halos = [.. _world.Lamps.Where(lamp => lamp.Halo > 0).SelectMany(lamp => new[] { new Vector4(lamp.Place, lamp.Halo), new Vector4(Limit(lamp.Color), 0) })];
        _haloCount = halos.Length / 2;
        _haloCorners = new VertexBuffer(device, s_corners, 4, BufferUsage.WriteOnly);
        _haloCorners.SetData([new Vector2(-1, -1), new Vector2(1, -1), new Vector2(-1, 1), new Vector2(1, 1)]);
        _haloIndices = new IndexBuffer(device, IndexElementSize.SixteenBits, 6, BufferUsage.WriteOnly);
        _haloIndices.SetData(new short[] { 0, 1, 2, 2, 1, 3 });
        if (_haloCount > 0)
        {
            _haloPlaces = new VertexBuffer(device, s_halos, _haloCount, BufferUsage.WriteOnly);
            _haloPlaces.SetData(halos);
        }

        foreach (var (image, pixels) in loaded.Images)
        {
            _work.Enqueue(() => _textures[image] = TextureLoader.Upload(_device, _sprites, pixels));
        }

        foreach (var batch in loaded.Batches)
        {
            _work.Enqueue(() => AddStill(batch));
        }

        foreach (var mover in _world.Movers)
        {
            _work.Enqueue(() => AddMover(mover));
        }

        foreach (var actor in _world.Actors)
        {
            _work.Enqueue(() => AddActor(actor));
        }

        _workCount = _work.Count;
    }

    public float Progress => _workCount == 0 ? 1 : 1 - (_work.Count / (float)_workCount);

    public World World => _world;

    /// <summary>
    /// Gets how many times the last picture asked the graphics card to draw.
    /// </summary>
    public int DrawCount { get; private set; }

    public long TriangleCount { get; private set; }

    /// <summary>
    /// Sends the next pieces to the graphics card for a short time, and tells if all of them are there.
    /// </summary>
    public bool Prepare(TimeSpan budget)
    {
        var watch = System.Diagnostics.Stopwatch.StartNew();
        while (watch.Elapsed < budget && _work.TryDequeue(out var step))
        {
            step();
        }

        return _work.Count == 0;
    }

    /// <summary>
    /// Moves everything to a time in seconds.
    /// </summary>
    public void Update(float time)
    {
        _time = time;
        if (_world.GetLamps is { } getLamps)
        {
            _lampGrid = new LampGrid(getLamps(time));
            UploadLamps();
        }

        Parallel.ForEach(_skinned, actor => actor.Move(time));
        if (_places.Length != _movings.Count)
        {
            _places = new Matrix[_movings.Count];
            _movingPlaces?.Dispose();
            _movingPlaces = _movings.Count > 0 ? new DynamicVertexBuffer(_device, s_places, _movings.Count, BufferUsage.WriteOnly) : null;
        }

        Parallel.For(0, _movings.Count, i => _places[i] = _movings[i].GetPlace(time));
        foreach (var actor in _skinned)
        {
            actor.Upload();
        }

        _movingPlaces?.SetData(_places, 0, _places.Length, SetDataOptions.Discard);
    }

    public void DrawShadows(Matrix view, float aspect)
    {
        (DrawCount, TriangleCount) = (0, 0);
        if (_world.Mood.ShadowStrength <= 0)
        {
            return;
        }

        var zoom = MathF.Tan(FieldOfView / 2);
        _shadows.Update(_world.Mood.Sun, view, zoom * aspect, zoom, _world.Mood.ShadowRange, _quality.ShadowSize);
        FreeTextures();
        _device.SetRenderTarget(_shadowMap);
        _device.Clear(Color.White);
        SetStates(BlendState.Opaque, DepthStencilState.Default);
        _effect.CurrentTechnique = _effect.Techniques["Shadow"];
        _effect.Parameters["Time"].SetValue(_time);
        for (var i = 0; i < SunShadows.Count; i++)
        {
            _device.Viewport = new Viewport(i * _quality.ShadowSize, 0, _quality.ShadowSize, _quality.ShadowSize);
            _effect.Parameters["ViewProjection"].SetValue(_shadows.Places[i]);
            // leaves out what is smaller than a few points of the picture of the sun
            DrawAll(new BoundingFrustum(_shadows.Places[i]), isShadow: true, material => GetKind(material) == Kind.Solid && _world.GetLook(material).HasShadow, smallest: _shadows.Texels[i] * SmallestShadow);
        }

        _device.SetRenderTarget(null);
    }

    /// <summary>
    /// Draws the scene in the current target, with the distance from the eye in the alpha.
    /// </summary>
    public void Draw(Matrix view, float aspect)
    {
        var projection = GetProjection(aspect);
        var viewProjection = view * projection;
        var eye = Matrix.Invert(view);
        var frustum = new BoundingFrustum(viewProjection);
        _eye = eye.Translation;
        SetScene(viewProjection, eye);
        SetStates(BlendState.Opaque, DepthStencilState.Default);
        _effect.CurrentTechnique = _effect.Techniques["Scene"];
        DrawAll(frustum, isShadow: false, material => GetKind(material) == Kind.Solid);
        DrawSky(view, projection);
        SetStates(_clear, DepthStencilState.DepthRead);
        _effect.CurrentTechnique = _effect.Techniques["Clear"];
        DrawAll(frustum, isShadow: false, material => GetKind(material) == Kind.Clear, eye.Translation);
        _device.BlendState = _light;
        DrawAll(frustum, isShadow: false, material => GetKind(material) == Kind.Light);
        DrawHalos();
    }

    public Matrix GetProjection(float aspect)
    {
        // sees much farther in space, where nothing is close to the eye
        var far = MathF.Max(_world.Mood.ShadowRange * 14, 1500);
        return Matrix.CreatePerspectiveFieldOfView(FieldOfView, aspect, far > 5000 ? 1 : NearPlane, far);
    }

    public void Dispose()
    {
        foreach (var texture in _textures.Values.Concat([_white, _flat, _grid, _lamps, _chance, _shadowMap]))
        {
            texture.Dispose();
        }

        foreach (var (vertices, indices) in _shapes.Values)
        {
            vertices.Dispose();
            indices.Dispose();
        }

        _room?.Dispose();
        _stills.ForEach(still => still.Places.Dispose());
        _skinned.ForEach(actor => actor.Dispose());
        foreach (var item in new IDisposable?[] { _movingPlaces, _haloCorners, _haloPlaces, _haloIndices, _effect, _sprites, _clear, _light, _halo })
        {
            item?.Dispose();
        }
    }

    // keeps the color of a lamp in its halo, but not all its strength
    private static Vector3 Limit(Vector3 color) => color / MathF.Max(1, MathF.Max(color.X, MathF.Max(color.Y, color.Z)));

    private void UploadLamps()
    {
        _grid.SetData(_lampGrid.Cells);
        if (_lampGrid.Lamps.Count > 0)
        {
            _lamps.SetData<Vector4>([.. _lampGrid.Lamps.SelectMany(lamp => new[] { new Vector4(lamp.Place, lamp.Radius), new Vector4(lamp.Color, 0), new Vector4(lamp.Direction, lamp.Cone) })]);
        }
    }

    private Texture2D CreatePixel(Color color)
    {
        var texture = new Texture2D(_device, 1, 1);
        texture.SetData([color]);
        return texture;
    }

    private (VertexBuffer Vertices, IndexBuffer Indices) GetShape(ModelVertex[] vertices, int[] indices)
    {
        if (!_shapes.TryGetValue(vertices, out var shape))
        {
            shape = (new VertexBuffer(_device, typeof(ModelVertex), vertices.Length, BufferUsage.WriteOnly), new IndexBuffer(_device, IndexElementSize.ThirtyTwoBits, indices.Length, BufferUsage.WriteOnly));
            shape.Vertices.SetData(vertices);
            shape.Indices.SetData(indices);
            _shapes[vertices] = shape;
        }

        return shape;
    }

    private void AddStill(SceneBatch batch)
    {
        var (vertices, indices) = GetShape(batch.Vertices, batch.Indices);
        var places = new VertexBuffer(_device, s_places, batch.Places.Length, BufferUsage.WriteOnly);
        places.SetData(batch.Places);
        _stills.Add(new Still(vertices, indices, batch.Indices.Length / 3, batch.Material, places, batch.Places.Length, batch.Bounds, batch.Places.Max(place => place.Right.Length()) * BoundingSphere.CreateFromBoundingBox(SceneBatcher.Measure(batch.Vertices, Matrix.Identity)).Radius, batch.IsSeen, batch.HasShadow));
    }

    private void AddMover(Mover mover)
    {
        foreach (var (part, node) in SceneBatcher.Freeze(mover.Model))
        {
            AddMoving(part, time => node * mover.GetPlace(time));
        }
    }

    private void AddMoving(ModelPart part, Func<float, Matrix> getPlace)
    {
        var (vertices, indices) = GetShape(part.Vertices, part.Indices);
        _movings.Add(new Moving(vertices, indices, part.Indices.Length / 3, part.Material, getPlace, BoundingSphere.CreateFromBoundingBox(SceneBatcher.Measure(part.Vertices, Matrix.Identity))));
    }

    private void AddActor(Actor actor)
    {
        var skinned = new Skinned(_device, actor);
        _skinned.Add(skinned);
        foreach (var (part, vertices) in skinned.Parts)
        {
            var indices = GetShape(part.Vertices, part.Indices).Indices;
            var size = Vector3.Distance(actor.Model.Bounds.Min, actor.Model.Bounds.Max);
            var bounds = new BoundingSphere((actor.Model.Bounds.Min + actor.Model.Bounds.Max) / 2, size);
            _movings.Add(new Moving(vertices, indices, part.Indices.Length / 3, part.Material, actor.GetPlace, bounds));
        }

        foreach (var part in actor.Model.Parts.Where(part => !part.IsSkinned && part.Indices.Length > 0 && actor.Model.Nodes[part.Node].IsVisible))
        {
            AddMoving(part, time => skinned.Nodes[part.Node] * actor.GetPlace(time));
        }

        foreach (var item in actor.Items)
        {
            foreach (var (part, node) in SceneBatcher.Freeze(item.Model))
            {
                AddMoving(part, time => node * item.Place * skinned.Nodes[item.Node] * actor.GetPlace(time));
            }
        }
    }

    private Kind GetKind(ModelMaterial material)
    {
        return _world.GetLook(material).IsAdditive ? Kind.Light : material.AlphaMode == AlphaMode.Blend ? Kind.Clear : Kind.Solid;
    }

    private bool IsTooFar(Still still)
    {
        return still.Radius < SmallestAngle * Vector3.Distance(_eye, Vector3.Clamp(_eye, still.Bounds.Min, still.Bounds.Max));
    }

    private void SetStates(BlendState blend, DepthStencilState depth)
    {
        _device.BlendState = blend;
        _device.DepthStencilState = depth;
        // draws both sides, because the games turn their triangles in different ways
        _device.RasterizerState = RasterizerState.CullNone;
    }

    private void FreeTextures()
    {
        for (var i = 0; i < 16; i++)
        {
            _device.Textures[i] = null;
        }
    }

    private void DrawAll(BoundingFrustum frustum, bool isShadow, Func<ModelMaterial, bool> isWanted, Vector3? eye = null, float smallest = 0)
    {
        IEnumerable<Still> stills = _stills.Where(still => (isShadow ? still.HasShadow : still.IsSeen) && still.Radius >= smallest && isWanted(still.Material) && (isShadow || !IsTooFar(still)) && frustum.Intersects(still.Bounds));
        if (eye is { } from)
        {
            // draws clear things from the back to the front, because each one covers what is already there
            stills = stills.OrderByDescending(still => Vector3.DistanceSquared((still.Bounds.Min + still.Bounds.Max) / 2, from));
        }
        else
        {
            // draws the closest first, so that the card does not light what a wall hides
            stills = isShadow ? stills : stills.OrderBy(still => Vector3.DistanceSquared(_eye, Vector3.Clamp(_eye, still.Bounds.Min, still.Bounds.Max)));
        }

        ModelMaterial? last = null;
        foreach (var still in stills)
        {
            SetMaterial(still.Material, isShadow, ref last);
            Draw(still.Vertices, still.Indices, still.Triangles, still.Places, 0, still.Copies);
        }

        for (var i = 0; i < _movings.Count; i++)
        {
            var moving = _movings[i];
            if (moving.Bounds.Radius * _places[i].Right.Length() >= smallest && isWanted(moving.Material) && frustum.Intersects(moving.Bounds.Transform(_places[i])))
            {
                SetMaterial(moving.Material, isShadow, ref last);
                Draw(moving.Vertices, moving.Indices, moving.Triangles, _movingPlaces!, i, 1);
            }
        }
    }

    private void Draw(VertexBuffer vertices, IndexBuffer indices, int triangles, VertexBuffer places, int first, int copies)
    {
        _device.SetVertexBuffers(new VertexBufferBinding(vertices), new VertexBufferBinding(places, first, 1));
        _device.Indices = indices;
        foreach (var pass in _effect.CurrentTechnique.Passes)
        {
            pass.Apply();
            _device.DrawInstancedPrimitives(PrimitiveType.TriangleList, 0, 0, triangles, copies);
        }

        DrawCount++;
        TriangleCount += triangles * copies;
    }

    private void SetScene(Matrix viewProjection, Matrix eye)
    {
        var mood = _world.Mood;
        var p = _effect.Parameters;
        p["ViewProjection"].SetValue(viewProjection);
        p["EyePosition"].SetValue(eye.Translation);
        p["EyeRight"].SetValue(eye.Right);
        p["EyeUp"].SetValue(eye.Up);
        p["Time"].SetValue(_time);
        p["SunDirection"].SetValue(mood.Sun);
        p["SunColor"].SetValue(mood.SunColor);
        p["Zenith"].SetValue(mood.Zenith);
        p["Horizon"].SetValue(mood.Horizon);
        p["Ground"].SetValue(mood.Ground);
        p["Ambient"].SetValue(mood.Ambient);
        p["FogColor"].SetValue(mood.Fog);
        p["FogDensity"].SetValue(mood.FogDensity);
        p["FogHeight"].SetValue(mood.FogHeight);
        p["Stars"].SetValue(mood.Stars);
        p["Clouds"].SetValue(mood.Clouds);
        for (var i = 0; i < SunShadows.Count; i++)
        {
            p[$"ShadowMatrix{i}"].SetValue(_shadows.Places[i]);
        }

        p["ShadowEnds"].SetValue(new Vector3(_shadows.Ends[0], _shadows.Ends[1], _shadows.Ends[2]));
        p["ShadowTexels"].SetValue(new Vector3(_shadows.Texels[0], _shadows.Texels[1], _shadows.Texels[2]));
        p["ShadowSize"].SetValue((float)_quality.ShadowSize);
        p["ShadowStrength"].SetValue(mood.ShadowStrength);
        p["ShadowMap"].SetValue(_shadowMap);
        p["GridMap"].SetValue(_grid);
        p["LampMap"].SetValue(_lamps);
        p["ChanceMap"].SetValue(_chance);
        p["GridCorner"].SetValue(_lampGrid.Corner);
        p["GridCell"].SetValue(_lampGrid.CellSize);
        p["GridSize"].SetValue((float)LampGrid.Size);
        p["LampCount"].SetValue((float)_lampGrid.Lamps.Count);
        p["SkyLight"].SetValue(_world.SkyLight);
        p["Lit"].SetValue(_room is null ? 0f : 1f);
        p["RoomMap"].SetValue(_room ?? _white);
        if (_world.Around is { } around)
        {
            p["RoomCenter"].SetValue(around.Center);
            p["RoomMin"].SetValue(around.Min);
            p["RoomMax"].SetValue(around.Max);
            p["RoomLight"].SetValue(_roomLight);
        }
    }

    private void SetMaterial(ModelMaterial material, bool isShadow, ref ModelMaterial? last)
    {
        if (ReferenceEquals(material, last))
        {
            return;
        }

        last = material;
        var look = _world.GetLook(material);
        var p = _effect.Parameters;
        var isCutout = material.AlphaMode == AlphaMode.Cutout
                       || (material.AlphaMode == AlphaMode.Unknown && material.BaseMap is { } image && _loaded.Images.TryGetValue(image, out var pixels) && pixels.IsCutout);
        p["AlphaCutoff"].SetValue(isCutout ? material.AlphaCutoff : -1);
        p["BaseColor"].SetValue(new Vector4(material.Color, material.Opacity));
        p["Wind"].SetValue(look.Wind);
        var flow = look.Flow * _time;
        var placement = material.GetPlacement(MaterialMap.Base);
        var (size, start) = look.GetPicture(_time);
        p["UvTurn"].SetValue(placement.Turn * size);
        // stays between zero and one, because large numbers lose their last digits
        p["UvMove"].SetValue((placement.Move * size) + start + new Vector2(flow.X % 1, flow.Y % 1));
        p["BaseMap"].SetValue(GetTexture(material.BaseMap, _white));
        if (isShadow)
        {
            return;
        }

        p["TeamColor"].SetValue(look.Team is { } team ? new Vector4(team, 1) : Vector4.Zero);
        p["Emissive"].SetValue(material.Emissive);
        p["Metallic"].SetValue(material.Metallic);
        p["Roughness"].SetValue(material.Roughness);
        p["NormalScale"].SetValue(material.NormalMap is null ? 0 : material.NormalScale);
        p["OcclusionStrength"].SetValue(material.OcclusionStrength);
        p["OcclusionSecond"].SetValue(material.GetPlacement(MaterialMap.Occlusion).IsSecond ? 1f : 0f);
        p["Unlit"].SetValue(material.IsUnlit ? 1f : 0f);
        p["Water"].SetValue(look.IsWater ? 1f : 0f);
        p["Rim"].SetValue(look.Rim);
        p["NormalMap"].SetValue(GetTexture(material.NormalMap, _flat));
        p["MetalMap"].SetValue(GetTexture(material.MetalMap, _white));
        p["RoughMap"].SetValue(GetTexture(material.RoughMap, _white));
        p["OcclusionMap"].SetValue(GetTexture(material.OcclusionMap, _white));
        p["EmissiveMap"].SetValue(GetTexture(material.EmissiveMap, _white));
    }

    private Texture2D GetTexture(ModelImage? image, Texture2D fallback)
    {
        return image is not null && _textures.TryGetValue(image, out var texture) ? texture : fallback;
    }

    private void DrawSky(Matrix view, Matrix projection)
    {
        view.Translation = Vector3.Zero;
        _device.DepthStencilState = DepthStencilState.DepthRead;
        _effect.Parameters["SkyMatrix"].SetValue(Matrix.Invert(view * projection));
        if (_world.SkyBox.Count == Sides.Length)
        {
            _effect.CurrentTechnique = _effect.Techniques["Box"];
            for (var i = 0; i < Sides.Length; i++)
            {
                _effect.Parameters["BaseMap"].SetValue(GetTexture(_world.SkyBox[i], _white));
                _effect.Parameters["SideCenter"].SetValue(Sides[i].Center);
                _effect.Parameters["SideRight"].SetValue(Sides[i].Right);
                _effect.Parameters["SideDown"].SetValue(Sides[i].Down);
                _effect.CurrentTechnique.Passes[0].Apply();
                _device.DrawUserPrimitives(PrimitiveType.TriangleStrip, PostEffects.Full, 0, 2);
            }

            return;
        }

        _effect.CurrentTechnique = _effect.Techniques["Sky"];
        _effect.CurrentTechnique.Passes[0].Apply();
        _device.DrawUserPrimitives(PrimitiveType.TriangleStrip, PostEffects.Full, 0, 2);
    }

    private void DrawHalos()
    {
        if (_haloPlaces is null)
        {
            return;
        }

        SetStates(_halo, DepthStencilState.DepthRead);
        _effect.CurrentTechnique = _effect.Techniques["Halo"];
        _effect.CurrentTechnique.Passes[0].Apply();
        _device.SetVertexBuffers(new VertexBufferBinding(_haloCorners), new VertexBufferBinding(_haloPlaces, 0, 1));
        _device.Indices = _haloIndices;
        _device.DrawInstancedPrimitives(PrimitiveType.TriangleList, 0, 0, 2, _haloCount);
        DrawCount++;
    }

    private enum Kind
    {
        Solid,
        Clear,
        Light
    }

    private sealed record Still(VertexBuffer Vertices, IndexBuffer Indices, int Triangles, ModelMaterial Material, VertexBuffer Places, int Copies, BoundingBox Bounds, float Radius, bool IsSeen, bool HasShadow);

    private sealed record Moving(VertexBuffer Vertices, IndexBuffer Indices, int Triangles, ModelMaterial Material, Func<float, Matrix> GetPlace, BoundingSphere Bounds);

    /// <summary>
    /// Bends the parts of one actor with its bones, on the processor.
    /// </summary>
    private sealed class Skinned : IDisposable
    {
        private readonly Actor _actor;
        private readonly List<ModelVertex[]> _results = [];

        public Skinned(GraphicsDevice device, Actor actor)
        {
            _actor = actor;
            Nodes = actor.Model.Animate(null, 0);
            foreach (var part in actor.Model.Parts.Where(part => part.IsSkinned && part.Indices.Length > 0))
            {
                Parts.Add((part, new DynamicVertexBuffer(device, typeof(ModelVertex), part.Vertices.Length, BufferUsage.WriteOnly)));
                _results.Add(new ModelVertex[part.Vertices.Length]);
            }
        }

        public Matrix[] Nodes { get; private set; }

        public List<(ModelPart Part, DynamicVertexBuffer Vertices)> Parts { get; } = [];

        public void Move(float time)
        {
            Nodes = _actor.Model.Animate(_actor.Clip, (time * _actor.Speed) + _actor.Start);
            for (var i = 0; i < Parts.Count; i++)
            {
                ModelScene.Skin(Parts[i].Part, Nodes, _results[i]);
            }
        }

        public void Upload()
        {
            for (var i = 0; i < Parts.Count; i++)
            {
                Parts[i].Vertices.SetData(_results[i], 0, _results[i].Length, SetDataOptions.Discard);
            }
        }

        public void Dispose()
        {
            Parts.ForEach(part => part.Vertices.Dispose());
        }
    }
}
