using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using ModelViewer.Scene;

namespace ModelViewer.Drawing;

/// <summary>
/// What the renderer shows: the whole material, or one of its ingredients.
/// </summary>
public enum MaterialChannel
{
    Material,
    Color,
    Normals,
    Metal,
    Roughness,
    Occlusion,
    Emission
}

public sealed record RenderOptions(bool IsWireframe, bool HasTextures, MaterialChannel Channel, Vector3 Light, PartsPanel? Parts = null);

/// <summary>
/// Holds one model on the graphics card and draws it with the shader Material.fx.
/// </summary>
public sealed class ModelRenderer : IDisposable
{
    // is the number of images that a shader can read
    private const int SamplerCount = 16;

    // leaves out the smallest copies of the picture, which mix the model with the dark window around it and would turn a rough glass black
    private const int UnusedLevels = 5;

    // is written in the shader too
    private const int ShadowMapSize = 1024;

    // leaves room around the model, because an animation goes out of its box
    private const float ShadowMargin = 1.6f;
    private const float GroundSize = 5;

    private static readonly VertexPosition[] s_ground =
        [new(new Vector3(-1, 0, -1)), new(new Vector3(1, 0, -1)), new(new Vector3(-1, 0, 1)), new(new Vector3(1, 0, 1))];

    private readonly GraphicsDevice _device;
    private readonly Effect _effect;
    private readonly Texture2D _white;
    private readonly Texture2D _flat;
    private readonly Texture2D _along;
    private RenderTarget2D? _picture;
    private readonly ReflectionMap _reflections;
    private readonly SpriteBatch _spriteBatch;
    private readonly RenderTarget2D _shadowMap;
    private readonly Queue<ModelPart> _missingParts;
    private readonly List<PartBuffers> _parts = [];
    private readonly Dictionary<ModelImage, Texture2D> _textures = new(ReferenceEqualityComparer.Instance);
    private readonly HashSet<ModelImage> _cutouts = new(ReferenceEqualityComparer.Instance);
    private readonly List<string> _warnings = [];
    private IReadOnlyDictionary<ModelMaterial, ModelMaterial> _changes = new Dictionary<ModelMaterial, ModelMaterial>();
    private readonly RasterizerState _solid = new() { CullMode = CullMode.None };
    private readonly RasterizerState _front = new() { CullMode = CullMode.CullClockwiseFace };
    private readonly RasterizerState _mirroredFront = new() { CullMode = CullMode.CullCounterClockwiseFace };
    private readonly RasterizerState _wireframe = new() { CullMode = CullMode.None, FillMode = FillMode.WireFrame };

    public ModelRenderer(GraphicsDevice device, ModelScene scene, ReflectionMap reflections)
    {
        _device = device;
        _reflections = reflections;
        Scene = scene;
        VisibleNodes = scene.AnimateVisibility(null, 0);
        _missingParts = new Queue<ModelPart>(scene.Parts);
        _spriteBatch = new SpriteBatch(device);
        _effect = new Effect(device, ReadShader());
        _shadowMap = new RenderTarget2D(device, ShadowMapSize, ShadowMapSize, false, SurfaceFormat.Single, DepthFormat.Depth24);
        _white = CreatePixel(device, Color.White);
        // points straight out of the surface
        _flat = CreatePixel(device, new Color(128, 128, 255));
        // goes to the right of the image
        _along = CreatePixel(device, new Color(255, 128, 255));
    }

    public ModelScene Scene { get; }

    /// <summary>
    /// Gets or sets the lamps that light the model.
    /// </summary>
    public LampSet Lamps { get; set; } = LampSet.Studio;

    /// <summary>
    /// Gets or sets the nodes that the file shows at this moment.
    /// </summary>
    public IReadOnlyList<bool> VisibleNodes { get; set; }

    /// <summary>
    /// Gets or sets the version of the model to draw, or nothing for the materials of the parts.
    /// </summary>
    public ModelVariant? Variant { get; set; }

    /// <summary>
    /// Replaces some materials by what an animation makes of them at this moment.
    /// </summary>
    public void ChangeMaterials(IReadOnlyDictionary<ModelMaterial, ModelMaterial> changes)
    {
        _changes = changes;
    }

    /// <summary>
    /// Gets the images that the graphics card could not take.
    /// </summary>
    public IReadOnlyList<string> Warnings => _warnings;

    public void AddImage(LoadedImage image)
    {
        if (image.Pixels is not { } pixels)
        {
            _warnings.Add(image.Error!);
            return;
        }

        _textures[image.Source] = TextureLoader.Upload(_device, _spriteBatch, pixels);
        if (pixels.IsCutout)
        {
            _cutouts.Add(image.Source);
        }
    }

    /// <summary>
    /// Puts the next part on the graphics card, or tells that there is none left.
    /// </summary>
    public bool AddPart()
    {
        if (!_missingParts.TryDequeue(out var part))
        {
            return false;
        }

        _parts.Add(new PartBuffers(_device, part, Scene.Parts.Count - _missingParts.Count - 1));
        return true;
    }

    /// <summary>
    /// Takes a picture of the model from the main lamp, which tells the two other draws where the shadows are.
    /// Moves the parts with their bones too, so it comes first in every frame.
    /// </summary>
    public void DrawShadowMap(Matrix[] nodes, float[][] shapes, Matrix world, BoundingBox bounds, PartsPanel? parts)
    {
        var center = (bounds.Min + bounds.Max) / 2;
        // keeps a size for a model that is a single point
        var radius = MathF.Max(Vector3.Distance(bounds.Min, bounds.Max) / 2, 1e-4f) * ShadowMargin;
        var sun = Lamps.Sun ?? LampSet.KeyLamp;
        // needs another top for a sun right above the model
        var shadowMatrix = Matrix.CreateLookAt(center + (sun * radius * 2), center, MathF.Abs(sun.Y) > 0.99f ? Vector3.Forward : Vector3.Up)
                           * Matrix.CreateOrthographic(radius * 2, radius * 2, radius, radius * 3);
        SetLamps();
        _effect.Parameters["ShadowMatrix"].SetValue(shadowMatrix);
        _effect.Parameters["ShadowTexel"].SetValue(radius * 2 / ShadowMapSize);

        FreeTextures();
        _device.SetRenderTarget(_shadowMap);
        _device.Clear(Color.White);
        _device.RasterizerState = _solid;
        _device.DepthStencilState = DepthStencilState.Default;
        _device.BlendState = BlendState.Opaque;
        UseTechnique("ShadowMap");
        foreach (var part in _parts.Where(part => IsVisible(part, parts)))
        {
            part.Update(nodes, shapes[part.Index]);
            // lets the light through clear glass
            if (!IsBlended(part) && (!IsGlass(part) || GetMaterial(part).IsScattering))
            {
                var partWorld = GetWorld(part.Part, nodes, world);
                _effect.Parameters["WorldViewProjection"].SetValue(partWorld * shadowMatrix);
                SetSides(GetMaterial(part), partWorld);
                SetMaterial(GetMaterial(part), hasTextures: true);
                DrawTriangles(part);
            }
        }

        _device.SetRenderTarget(null);
    }

    public void DrawGround(BoundingBox bounds, Color color, Matrix viewProjection)
    {
        var center = (bounds.Min + bounds.Max) / 2;
        UseTechnique("Ground");
        _effect.Parameters["GroundCenter"].SetValue(new Vector3(center.X, bounds.Min.Y, center.Z));
        _effect.Parameters["GroundRadius"].SetValue(MathF.Max(Vector3.Distance(bounds.Min, bounds.Max) / 2, 1e-4f) * GroundSize);
        _effect.Parameters["GroundColor"].SetValue(color.ToVector3());
        _effect.Parameters["WorldViewProjection"].SetValue(viewProjection);
        _effect.Parameters["ShadowMap"].SetValue(_shadowMap);
        _device.RasterizerState = _solid;
        _device.DepthStencilState = DepthStencilState.None;
        _device.BlendState = BlendState.NonPremultiplied;
        foreach (var pass in _effect.CurrentTechnique.Passes)
        {
            pass.Apply();
            _device.DrawUserPrimitives(PrimitiveType.TriangleStrip, s_ground, 0, 2);
        }
    }

    /// <summary>
    /// Tells if a visible part is made of glass, which needs a picture of the rest first.
    /// </summary>
    public bool HasGlass(PartsPanel? parts)
    {
        return _parts.Exists(part => IsGlass(part) && IsVisible(part, parts));
    }

    /// <summary>
    /// Sends the next draws to the picture that the glass shows through, until <see cref="EndPicture"/>.
    /// </summary>
    public void BeginPicture()
    {
        var window = _device.PresentationParameters;
        if (_picture is null || _picture.Width != window.BackBufferWidth || _picture.Height != window.BackBufferHeight)
        {
            _picture?.Dispose();
            // has smaller copies too, which a rough glass reads
            _picture = new RenderTarget2D(_device, window.BackBufferWidth, window.BackBufferHeight, true, SurfaceFormat.Color, DepthFormat.Depth24);
        }

        FreeTextures();
        _device.SetRenderTarget(_picture);
        _device.Clear(Color.Black);
    }

    public void EndPicture()
    {
        _device.SetRenderTarget(null);
    }

    /// <summary>
    /// Draws the model, or only what is seen through its glass.
    /// </summary>
    public void Draw(Matrix[] nodes, Matrix world, Matrix view, Matrix projection, RenderOptions options, bool hasGlass = true)
    {
        var eye = Matrix.Invert(view).Translation;
        _device.RasterizerState = options.IsWireframe ? _wireframe : _solid;
        _effect.Parameters["ShadowMap"].SetValue(_shadowMap);
        _effect.Parameters["ReflectionPhoto"].SetValue(_reflections.Texture);
        _effect.Parameters["Ambient"].SetValue(_reflections.Ambient);
        _effect.Parameters["EyePosition"].SetValue(eye);
        _effect.Parameters["Channel"].SetValue((float)options.Channel);
        _effect.Parameters["Light"].SetValue(options.Light);
        var place = view * projection;
        _effect.Parameters["PictureRight"].SetValue(new Vector4(place.M11, place.M21, place.M31, place.M41));
        _effect.Parameters["PictureTop"].SetValue(new Vector4(place.M12, place.M22, place.M32, place.M42));
        _effect.Parameters["PictureDepth"].SetValue(new Vector4(place.M14, place.M24, place.M34, place.M44));

        _device.DepthStencilState = DepthStencilState.Default;
        _device.BlendState = BlendState.Opaque;
        var technique = "";
        foreach (var part in _parts.Where(part => IsVisible(part, options.Parts) && !IsBlended(part) && !IsGlass(part)))
        {
            if (technique != GetSolidTechnique(part))
            {
                technique = GetSolidTechnique(part);
                UseTechnique(technique);
            }

            Draw(part, nodes, world, view * projection, options);
        }

        // draws what is clear after the rest and from the back to the front, because each layer covers what is already there
        foreach (var part in _parts.Where(part => IsVisible(part, options.Parts) && (IsGlass(part) ? hasGlass : IsBlended(part)))
                     .OrderByDescending(part => Vector3.DistanceSquared(part.GetCenter(nodes, world), eye)))
        {
            var isGlass = IsGlass(part);
            UseTechnique(!isGlass ? GetSolidTechnique(part) : GetMaterial(part).IsScattering ? "Skin" : "Glass");
            if (isGlass)
            {
                var area = _device.Viewport.Bounds;
                var size = new Vector2(_picture!.Width, _picture.Height);
                _effect.Parameters["Picture"].SetValue(_picture);
                _effect.Parameters["PictureArea"].SetValue(new Vector4(area.X / size.X, area.Y / size.Y, area.Width / size.X, area.Height / size.Y));
                _effect.Parameters["PictureLevels"].SetValue((float)Math.Max(0, _picture.LevelCount - UnusedLevels));
            }

            // hides what is behind the glass, because the glass already shows it at another place
            _device.DepthStencilState = isGlass ? DepthStencilState.Default : DepthStencilState.DepthRead;
            _device.BlendState = IsBlended(part) ? BlendState.NonPremultiplied : BlendState.Opaque;
            Draw(part, nodes, world, view * projection, options);
        }
    }

    public void Dispose()
    {
        _effect.Dispose();
        _spriteBatch.Dispose();
        _shadowMap.Dispose();
        _white.Dispose();
        _flat.Dispose();
        _along.Dispose();
        _picture?.Dispose();
        _solid.Dispose();
        _front.Dispose();
        _mirroredFront.Dispose();
        _wireframe.Dispose();
        foreach (var texture in _textures.Values)
        {
            texture.Dispose();
        }

        foreach (var part in _parts)
        {
            part.Dispose();
        }
    }

    private static byte[] ReadShader()
    {
        using var stream = typeof(ModelRenderer).Assembly.GetManifestResourceStream("Material.mgfxo")!;
        using var memory = new MemoryStream();
        stream.CopyTo(memory);
        return memory.ToArray();
    }

    private static Texture2D CreatePixel(GraphicsDevice device, Color color)
    {
        var texture = new Texture2D(device, 1, 1);
        texture.SetData([color]);
        return texture;
    }

    private static Matrix GetWorld(ModelPart part, Matrix[] nodes, Matrix world)
    {
        return part.IsSkinned ? world : nodes[part.Node] * world;
    }

    private bool IsVisible(PartBuffers buffers, PartsPanel? parts)
    {
        return VisibleNodes[buffers.Part.Node] && (parts?.IsVisible(buffers.Part) ?? true);
    }

    private ModelMaterial GetMaterial(PartBuffers buffers)
    {
        var material = Variant?.Materials[buffers.Index] ?? buffers.Part.Material;
        return _changes.GetValueOrDefault(material, material);
    }

    // is asked in each frame, because glass can become solid in another version of the model
    private bool IsBlended(PartBuffers buffers)
    {
        return GetMaterial(buffers).AlphaMode == AlphaMode.Blend;
    }

    private bool IsGlass(PartBuffers buffers)
    {
        return GetMaterial(buffers).Transmission > 0;
    }

    private string GetSolidTechnique(PartBuffers buffers)
    {
        return GetMaterial(buffers).Leaf > 0 ? "Leaves" : "Material";
    }

    private void SetLamps()
    {
        _effect.Parameters["LampCount"].SetValue((float)Lamps.Count);
        _effect.Parameters["LampPlace"].SetValue(Lamps.Places.ToArray());
        _effect.Parameters["LampColor"].SetValue(Lamps.Colors.ToArray());
        _effect.Parameters["LampTarget"].SetValue(Lamps.Targets.ToArray());
        _effect.Parameters["LampFade"].SetValue(Lamps.Fades.ToArray());
        _effect.Parameters["Room"].SetValue(Lamps.Room);
        _effect.Parameters["ShadowStrength"].SetValue(Lamps.Sun is null ? 0f : 1f);
        _effect.Parameters["GroundLamps"].SetValue(Lamps.IsFromFile ? 1f : 0f);
    }

    private void UseTechnique(string name)
    {
        _effect.CurrentTechnique = _effect.Techniques[name];
        // comes again after each change, because a technique gives its own numbers to the images that need another setting
        // frees the images too, because OpenGL keeps the setting in the image, so one that stays at its old number would change it
        FreeTextures();
        for (var i = 0; i < SamplerCount; i++)
        {
            _device.SamplerStates[i] = SamplerState.AnisotropicWrap;
        }
    }

    // comes before a picture is drawn too, because the graphics card cannot read it at the same time
    private void FreeTextures()
    {
        for (var i = 0; i < SamplerCount; i++)
        {
            _device.Textures[i] = null;
        }
    }

    private void DrawTriangles(PartBuffers buffers)
    {
        _device.SetVertexBuffer(buffers.Vertices);
        _device.Indices = buffers.Indices;
        foreach (var pass in _effect.CurrentTechnique.Passes)
        {
            pass.Apply();
            _device.DrawIndexedPrimitives(PrimitiveType.TriangleList, 0, 0, buffers.Part.Indices.Length / 3);
        }
    }

    private void Draw(PartBuffers buffers, Matrix[] nodes, Matrix world, Matrix viewProjection, RenderOptions options)
    {
        var part = buffers.Part;
        var partWorld = GetWorld(part, nodes, world);
        _effect.Parameters["World"].SetValue(partWorld);
        _effect.Parameters["WorldViewProjection"].SetValue(partWorld * viewProjection);
        // keeps the normals at a right angle when a part is stretched on one axis. A flat part has no inverse.
        _effect.Parameters["NormalMatrix"].SetValue(
            partWorld.Determinant() == 0 ? partWorld : Matrix.Transpose(Matrix.Invert(partWorld)));
        _effect.Parameters["Highlight"].SetValue(ReferenceEquals(part, options.Parts?.PointedPart) ? 1f : 0f);
        var material = GetMaterial(buffers);
        SetMaterial(material, options.HasTextures);
        // follows the size of the part, because the file gives the thickness before the part is placed
        _effect.Parameters["Thickness"].SetValue(material.Thickness * MathF.Cbrt(MathF.Abs(partWorld.Determinant())));
        if (!options.IsWireframe)
        {
            SetSides(material, partWorld);
        }

        DrawTriangles(buffers);
    }

    private void SetSides(ModelMaterial material, Matrix partWorld)
    {
        // turns the test around for a mirrored part, because its triangles turn the other way on the screen
        _device.RasterizerState = !material.IsSingleSided ? _solid : partWorld.Determinant() < 0 ? _mirroredFront : _front;
    }

    private void SetMaterial(ModelMaterial material, bool hasTextures)
    {
        var isCutout = material.AlphaMode == AlphaMode.Cutout
                       || (material.AlphaMode == AlphaMode.Unknown && material.BaseMap is { } image
                           && _cutouts.Contains(image));
        _effect.Parameters["BaseColor"].SetValue(new Vector4(material.Color, material.Opacity));
        _effect.Parameters["Emissive"].SetValue(material.Emissive);
        _effect.Parameters["Metallic"].SetValue(material.Metallic);
        _effect.Parameters["Roughness"].SetValue(material.Roughness);
        _effect.Parameters["NormalScale"].SetValue(material.NormalScale);
        _effect.Parameters["Coat"].SetValue(material.Coat);
        _effect.Parameters["CoatRoughness"].SetValue(material.CoatRoughness);
        _effect.Parameters["CoatNormalScale"].SetValue(material.CoatNormalScale);
        _effect.Parameters["Sheen"].SetValue(material.Sheen);
        _effect.Parameters["SheenRoughness"].SetValue(material.SheenRoughness);
        _effect.Parameters["Film"].SetValue(material.Film);
        _effect.Parameters["FilmIor"].SetValue(material.FilmIor);
        _effect.Parameters["ThinnestFilm"].SetValue(material.ThinnestFilm);
        _effect.Parameters["ThickestFilm"].SetValue(material.ThickestFilm);
        _effect.Parameters["Ior"].SetValue(material.Ior);
        _effect.Parameters["Specular"].SetValue(material.Specular);
        _effect.Parameters["SpecularColor"].SetValue(material.SpecularColor);
        _effect.Parameters["Transmission"].SetValue(material.Transmission);
        _effect.Parameters["Absorption"].SetValue(material.Absorption);
        _effect.Parameters["Leaf"].SetValue(material.Leaf);
        _effect.Parameters["LeafColor"].SetValue(material.LeafColor);
        _effect.Parameters["Scatter"].SetValue(material.Scatter);
        _effect.Parameters["ScatterColor"].SetValue(material.ScatterColor);
        _effect.Parameters["ScatterDirection"].SetValue(material.ScatterDirection);
        _effect.Parameters["Dispersion"].SetValue(material.Dispersion);
        // shares its place in the shader with the separate opacity, which no format has at the same time
        _effect.Parameters["Anisotropy"].SetValue(material.OpacityMap is null ? material.Anisotropy : 0);
        _effect.Parameters["AnisotropyDirection"].SetValue(new Vector2(MathF.Cos(material.AnisotropyRotation), MathF.Sin(material.AnisotropyRotation)));
        _effect.Parameters["OcclusionStrength"].SetValue(material.OcclusionStrength);
        _effect.Parameters["AlphaCutoff"].SetValue(isCutout ? material.AlphaCutoff : -1);
        _effect.Parameters["Unlit"].SetValue(material.IsUnlit ? 1f : 0f);
        SetMap(MaterialMap.Base, material.BaseMap, _white);
        SetMap(MaterialMap.Metal, material.MetalMap, _white);
        SetMap(MaterialMap.Rough, material.RoughMap, _white);
        SetMap(MaterialMap.Normal, material.NormalMap, _flat);
        SetMap(MaterialMap.Occlusion, material.OcclusionMap, _white);
        SetMap(MaterialMap.Emissive, material.EmissiveMap, _white);
        SetMap(MaterialMap.Opacity, material.OpacityMap, _white);
        if (material.OpacityMap is null && material.Anisotropy > 0)
        {
            SetMap(MaterialMap.Anisotropy, material.AnisotropyMap, _along, MaterialMap.Opacity);
        }

        SetMap(MaterialMap.Coat, material.CoatMap, _white);
        SetMap(MaterialMap.CoatRough, material.CoatRoughMap, _white);
        SetMap(MaterialMap.CoatNormal, material.CoatNormalMap, _flat);
        if (material.Sheen != Vector3.Zero)
        {
            SetMap(MaterialMap.SheenColor, material.SheenColorMap, _white);
            SetMap(MaterialMap.SheenRough, material.SheenRoughMap, _white);
        }
        else
        {
            // uses the places of the fabric, because a pixel shader has no other one left
            SetMap(MaterialMap.SpecularColor, material.SpecularColorMap, _white, MaterialMap.SheenColor);
            SetMap(MaterialMap.Specular, material.SpecularMap, _white, MaterialMap.SheenRough);
        }

        SetMap(MaterialMap.Film, material.FilmMap, _white);
        SetMap(MaterialMap.FilmThickness, material.FilmThicknessMap, _white);
        SetMap(MaterialMap.Transmission, material.TransmissionMap, _white);
        SetMap(MaterialMap.Thickness, material.ThicknessMap, _white);
        SetMap(MaterialMap.Leaf, material.LeafMap, _white);
        SetMap(MaterialMap.LeafColor, material.LeafColorMap, _white);
        SetMap(MaterialMap.Scatter, material.ScatterMap, _white);
        SetMap(MaterialMap.ScatterColor, material.ScatterColorMap, _white);

        void SetMap(MaterialMap map, ModelImage? image, Texture2D fallback, MaterialMap? slot = null)
        {
            var texture = hasTextures && image is not null ? _textures.GetValueOrDefault(image) : null;
            var placement = material.GetPlacement(map);
            _effect.Parameters[$"{slot ?? map}Map"].SetValue(texture ?? fallback);
            // moves with the setting of the place that it borrows, when it has none of its own
            var setting = _effect.Parameters[$"{map}Turn"] is null ? slot : map;
            _effect.Parameters[$"{setting}Turn"].SetValue(placement.Turn);
            _effect.Parameters[$"{setting}Move"].SetValue(new Vector3(placement.Move, placement.IsSecond ? 1 : 0));
        }
    }

    private sealed class PartBuffers : IDisposable
    {
        private readonly ModelVertex[] _shaped;
        private readonly ModelVertex[] _skinned;
        private readonly Vector3 _center;

        public PartBuffers(GraphicsDevice device, ModelPart part, int index)
        {
            Part = part;
            Index = index;
            _center = part.Vertices.Aggregate(Vector3.Zero, (sum, vertex) => sum + vertex.Position) / Math.Max(1, part.Vertices.Length);
            Vertices = part.IsSkinned || part.Morphs.Count > 0
                ? new DynamicVertexBuffer(device, typeof(ModelVertex), part.Vertices.Length, BufferUsage.WriteOnly)
                : new VertexBuffer(device, typeof(ModelVertex), part.Vertices.Length, BufferUsage.WriteOnly);
            Vertices.SetData(part.Vertices);
            Indices = new IndexBuffer(device, IndexElementSize.ThirtyTwoBits, part.Indices.Length, BufferUsage.WriteOnly);
            Indices.SetData(part.Indices);
            _shaped = part.Morphs.Count > 0 ? new ModelVertex[part.Vertices.Length] : part.Vertices;
            _skinned = part.IsSkinned ? new ModelVertex[part.Vertices.Length] : [];
        }

        public ModelPart Part { get; }

        /// <summary>
        /// Gets the place of the part in the model.
        /// </summary>
        public int Index { get; }

        public VertexBuffer Vertices { get; }

        public IndexBuffer Indices { get; }

        /// <summary>
        /// Gets about where the part is. A part with bones is placed by the first one.
        /// </summary>
        public Vector3 GetCenter(Matrix[] nodes, Matrix world)
        {
            var node = Part.IsSkinned ? Part.Bones[0].Offset * nodes[Part.Bones[0].Node] : nodes[Part.Node];
            return Vector3.Transform(_center, node * world);
        }

        public void Update(Matrix[] nodes, float[] shapes)
        {
            if (Vertices is DynamicVertexBuffer dynamicVertices)
            {
                if (Part.Morphs.Count > 0)
                {
                    ModelScene.Morph(Part, shapes, _shaped);
                }

                if (Part.IsSkinned)
                {
                    ModelScene.Skin(Part, nodes, _shaped, _skinned);
                }

                var vertices = Part.IsSkinned ? _skinned : _shaped;
                dynamicVertices.SetData(vertices, 0, vertices.Length, SetDataOptions.Discard);
            }
        }

        public void Dispose()
        {
            Vertices.Dispose();
            Indices.Dispose();
        }
    }
}
