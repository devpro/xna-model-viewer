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
    private const int MapCount = 14;

    // is written in the shader too
    private const int ShadowMapSize = 1024;

    // leaves room around the model, because an animation goes out of its box
    private const float ShadowMargin = 1.6f;
    private const float GroundSize = 5;

    /// <summary>
    /// Gets the direction of the main lamp.
    /// </summary>
    public static Vector3 KeyLamp { get; } = Vector3.Normalize(new Vector3(-0.53f, 0.57f, 0.63f));

    private static readonly VertexPosition[] s_ground =
        [new(new Vector3(-1, 0, -1)), new(new Vector3(1, 0, -1)), new(new Vector3(-1, 0, 1)), new(new Vector3(1, 0, 1))];

    private readonly GraphicsDevice _device;
    private readonly Effect _effect;
    private readonly Texture2D _white;
    private readonly Texture2D _flat;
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
    private readonly RasterizerState _wireframe = new() { CullMode = CullMode.None, FillMode = FillMode.WireFrame };

    public ModelRenderer(GraphicsDevice device, ModelScene scene, ReflectionMap reflections)
    {
        _device = device;
        _reflections = reflections;
        Scene = scene;
        _missingParts = new Queue<ModelPart>(scene.Parts);
        _spriteBatch = new SpriteBatch(device);
        _effect = new Effect(device, ReadShader());
        _shadowMap = new RenderTarget2D(device, ShadowMapSize, ShadowMapSize, false, SurfaceFormat.Single, DepthFormat.Depth24);
        _white = CreatePixel(device, Color.White);
        // points straight out of the surface
        _flat = CreatePixel(device, new Color(128, 128, 255));
    }

    public ModelScene Scene { get; }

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
        var shadowMatrix = Matrix.CreateLookAt(center + (KeyLamp * radius * 2), center, Vector3.Up)
                           * Matrix.CreateOrthographic(radius * 2, radius * 2, radius, radius * 3);
        _effect.Parameters["KeyLamp"].SetValue(KeyLamp);
        _effect.Parameters["ShadowMatrix"].SetValue(shadowMatrix);
        _effect.Parameters["ShadowTexel"].SetValue(radius * 2 / ShadowMapSize);

        // frees the picture, because a texture cannot be read while it is drawn
        for (var i = 0; i < MapCount + 2; i++)
        {
            _device.Textures[i] = null;
        }

        _device.SetRenderTarget(_shadowMap);
        _device.Clear(Color.White);
        _device.RasterizerState = _solid;
        _device.DepthStencilState = DepthStencilState.Default;
        _device.BlendState = BlendState.Opaque;
        SetSamplers();
        _effect.CurrentTechnique = _effect.Techniques["ShadowMap"];
        foreach (var part in _parts.Where(part => parts?.IsVisible(part.Part) ?? true))
        {
            part.Update(nodes, shapes[part.Index]);
            // lets the light through glass
            if (!IsBlended(part))
            {
                _effect.Parameters["WorldViewProjection"].SetValue(GetWorld(part.Part, nodes, world) * shadowMatrix);
                SetMaterial(GetMaterial(part), hasTextures: true);
                DrawTriangles(part);
            }
        }

        _device.SetRenderTarget(null);
    }

    public void DrawGround(BoundingBox bounds, Color color, Matrix viewProjection)
    {
        var center = (bounds.Min + bounds.Max) / 2;
        _effect.CurrentTechnique = _effect.Techniques["Ground"];
        _effect.Parameters["GroundCenter"].SetValue(new Vector3(center.X, bounds.Min.Y, center.Z));
        _effect.Parameters["GroundRadius"].SetValue(MathF.Max(Vector3.Distance(bounds.Min, bounds.Max) / 2, 1e-4f) * GroundSize);
        _effect.Parameters["GroundColor"].SetValue(color.ToVector3());
        _effect.Parameters["WorldViewProjection"].SetValue(viewProjection);
        _effect.Parameters["ShadowMap"].SetValue(_shadowMap);
        _device.RasterizerState = _solid;
        _device.DepthStencilState = DepthStencilState.None;
        _device.BlendState = BlendState.NonPremultiplied;
        SetSamplers();
        foreach (var pass in _effect.CurrentTechnique.Passes)
        {
            pass.Apply();
            _device.DrawUserPrimitives(PrimitiveType.TriangleStrip, s_ground, 0, 2);
        }
    }

    public void Draw(Matrix[] nodes, Matrix world, Matrix view, Matrix projection, RenderOptions options)
    {
        var eye = Matrix.Invert(view).Translation;
        _device.RasterizerState = options.IsWireframe ? _wireframe : _solid;
        SetSamplers();
        _effect.CurrentTechnique = _effect.Techniques["Material"];
        _effect.Parameters["ShadowMap"].SetValue(_shadowMap);
        _effect.Parameters["ReflectionPhoto"].SetValue(_reflections.Texture);
        _effect.Parameters["Ambient"].SetValue(_reflections.Ambient);
        _effect.Parameters["EyePosition"].SetValue(eye);
        _effect.Parameters["Channel"].SetValue((float)options.Channel);
        _effect.Parameters["Light"].SetValue(options.Light);

        _device.DepthStencilState = DepthStencilState.Default;
        _device.BlendState = BlendState.Opaque;
        foreach (var part in _parts.Where(part => IsVisible(part) && !IsBlended(part)))
        {
            Draw(part, nodes, world, view * projection, options);
        }

        // draws glass after the rest and from the back to the front, because each layer covers what is already there
        _device.DepthStencilState = DepthStencilState.DepthRead;
        _device.BlendState = BlendState.NonPremultiplied;
        foreach (var part in _parts.Where(part => IsVisible(part) && IsBlended(part)).OrderByDescending(part => Vector3.DistanceSquared(part.GetCenter(nodes, world), eye)))
        {
            Draw(part, nodes, world, view * projection, options);
        }

        bool IsVisible(PartBuffers buffers) => options.Parts?.IsVisible(buffers.Part) ?? true;
    }

    public void Dispose()
    {
        _effect.Dispose();
        _spriteBatch.Dispose();
        _shadowMap.Dispose();
        _white.Dispose();
        _flat.Dispose();
        _solid.Dispose();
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

    private ModelMaterial GetMaterial(PartBuffers buffers)
    {
        return Variant?.Materials[buffers.Index] ?? buffers.Part.Material;
    }

    // is asked in each frame, because glass can become solid in another version of the model
    private bool IsBlended(PartBuffers buffers)
    {
        return GetMaterial(buffers).AlphaMode == AlphaMode.Blend;
    }

    private void SetSamplers()
    {
        for (var i = 0; i < MapCount; i++)
        {
            _device.SamplerStates[i] = SamplerState.AnisotropicWrap;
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
        SetMaterial(GetMaterial(buffers), options.HasTextures);
        DrawTriangles(buffers);
    }

    private void SetMaterial(ModelMaterial source, bool hasTextures)
    {
        var material = _changes.GetValueOrDefault(source, source);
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
        SetMap(MaterialMap.Coat, material.CoatMap, _white);
        SetMap(MaterialMap.CoatRough, material.CoatRoughMap, _white);
        SetMap(MaterialMap.CoatNormal, material.CoatNormalMap, _flat);
        SetMap(MaterialMap.SheenColor, material.SheenColorMap, _white);
        SetMap(MaterialMap.SheenRough, material.SheenRoughMap, _white);
        SetMap(MaterialMap.Film, material.FilmMap, _white);
        SetMap(MaterialMap.FilmThickness, material.FilmThicknessMap, _white);

        void SetMap(MaterialMap map, ModelImage? image, Texture2D fallback)
        {
            var texture = hasTextures && image is not null ? _textures.GetValueOrDefault(image) : null;
            var placement = material.GetPlacement(map);
            _effect.Parameters[$"{map}Map"].SetValue(texture ?? fallback);
            _effect.Parameters[$"{map}Turn"].SetValue(placement.Turn);
            _effect.Parameters[$"{map}Move"].SetValue(new Vector3(placement.Move, placement.IsSecond ? 1 : 0));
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
