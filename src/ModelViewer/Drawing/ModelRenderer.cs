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

public sealed record RenderOptions(bool IsWireframe, bool HasTextures, MaterialChannel Channel);

/// <summary>
/// Holds one model on the graphics card and draws it with the shader Material.fx.
/// </summary>
public sealed class ModelRenderer : IDisposable
{
    private const int MapCount = 7;

    // reads a few images at a time, because a large one takes 64 MB once it is decoded
    private const int ImagesAtOnce = 8;

    private readonly GraphicsDevice _device;
    private readonly Effect _effect;
    private readonly Texture2D _white;
    private readonly Texture2D _flat;
    private readonly List<PartBuffers> _solidParts;
    private readonly List<PartBuffers> _blendedParts;
    private readonly Dictionary<ModelImage, Texture2D> _textures = new(ReferenceEqualityComparer.Instance);
    private readonly HashSet<ModelImage> _cutouts = new(ReferenceEqualityComparer.Instance);
    private readonly List<string> _warnings = [];
    private readonly RasterizerState _solid = new() { CullMode = CullMode.None };
    private readonly RasterizerState _wireframe = new() { CullMode = CullMode.None, FillMode = FillMode.WireFrame };

    public ModelRenderer(GraphicsDevice device, ModelScene scene)
    {
        _device = device;
        _effect = new Effect(device, ReadShader());
        _white = CreatePixel(device, Color.White);
        // points straight out of the surface
        _flat = CreatePixel(device, new Color(128, 128, 255));
        LoadTextures(scene.Parts.SelectMany(part => part.Material.Images).Distinct(ReferenceEqualityComparer.Instance).Cast<ModelImage>());

        var parts = scene.Parts.ToLookup(part => part.Material.AlphaMode == AlphaMode.Blend);
        _solidParts = [.. parts[false].Select(part => new PartBuffers(device, part))];
        _blendedParts = [.. parts[true].Select(part => new PartBuffers(device, part))];
    }

    /// <summary>
    /// Gets the images that the graphics card could not take.
    /// </summary>
    public IReadOnlyList<string> Warnings => _warnings;

    public void Draw(Matrix[] nodes, Matrix world, Matrix view, Matrix projection, RenderOptions options)
    {
        var eye = Matrix.Invert(view).Translation;
        _device.RasterizerState = options.IsWireframe ? _wireframe : _solid;
        for (var i = 0; i < MapCount; i++)
        {
            _device.SamplerStates[i] = SamplerState.AnisotropicWrap;
        }

        _effect.Parameters["EyePosition"].SetValue(eye);
        _effect.Parameters["Channel"].SetValue((float)options.Channel);

        _device.DepthStencilState = DepthStencilState.Default;
        _device.BlendState = BlendState.Opaque;
        foreach (var part in _solidParts)
        {
            Draw(part, nodes, world, view * projection, options.HasTextures);
        }

        // draws glass after the rest and from the back to the front, because each layer covers what is already there
        _device.DepthStencilState = DepthStencilState.DepthRead;
        _device.BlendState = BlendState.NonPremultiplied;
        foreach (var part in _blendedParts.OrderByDescending(part => Vector3.DistanceSquared(part.GetCenter(nodes, world), eye)))
        {
            Draw(part, nodes, world, view * projection, options.HasTextures);
        }
    }

    public void Dispose()
    {
        _effect.Dispose();
        _white.Dispose();
        _flat.Dispose();
        _solid.Dispose();
        _wireframe.Dispose();
        foreach (var texture in _textures.Values)
        {
            texture.Dispose();
        }

        foreach (var part in _solidParts.Concat(_blendedParts))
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

    private void Draw(PartBuffers buffers, Matrix[] nodes, Matrix world, Matrix viewProjection, bool hasTextures)
    {
        var part = buffers.Part;
        buffers.Update(nodes);
        var partWorld = part.IsSkinned ? world : nodes[part.Node] * world;
        _effect.Parameters["World"].SetValue(partWorld);
        _effect.Parameters["WorldViewProjection"].SetValue(partWorld * viewProjection);
        // keeps the normals at a right angle when a part is stretched on one axis. A flat part has no inverse.
        _effect.Parameters["NormalMatrix"].SetValue(
            partWorld.Determinant() == 0 ? partWorld : Matrix.Transpose(Matrix.Invert(partWorld)));
        SetMaterial(part.Material, hasTextures);
        _device.SetVertexBuffer(buffers.Vertices);
        _device.Indices = buffers.Indices;
        foreach (var pass in _effect.CurrentTechnique.Passes)
        {
            pass.Apply();
            _device.DrawIndexedPrimitives(PrimitiveType.TriangleList, 0, 0, part.Indices.Length / 3);
        }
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
        _effect.Parameters["OcclusionStrength"].SetValue(material.OcclusionStrength);
        _effect.Parameters["AlphaCutoff"].SetValue(isCutout ? material.AlphaCutoff : -1);
        _effect.Parameters["Unlit"].SetValue(material.IsUnlit ? 1f : 0f);
        _effect.Parameters["SecondUvA"].SetValue(
            new Vector4(IsSecond(MaterialMaps.Base), IsSecond(MaterialMaps.Metal), IsSecond(MaterialMaps.Rough), IsSecond(MaterialMaps.Normal)));
        _effect.Parameters["SecondUvB"].SetValue(
            new Vector3(IsSecond(MaterialMaps.Occlusion), IsSecond(MaterialMaps.Emissive), IsSecond(MaterialMaps.Opacity)));
        SetMap("BaseMap", material.BaseMap, _white);
        SetMap("MetalMap", material.MetalMap, _white);
        SetMap("RoughMap", material.RoughMap, _white);
        SetMap("NormalMap", material.NormalMap, _flat);
        SetMap("OcclusionMap", material.OcclusionMap, _white);
        SetMap("EmissiveMap", material.EmissiveMap, _white);
        SetMap("OpacityMap", material.OpacityMap, _white);

        float IsSecond(MaterialMaps map) => material.SecondCoordinates.HasFlag(map) ? 1 : 0;

        void SetMap(string name, ModelImage? map, Texture2D fallback)
        {
            var texture = hasTextures && map is not null ? _textures.GetValueOrDefault(map) : null;
            _effect.Parameters[name].SetValue(texture ?? fallback);
        }
    }

    private void LoadTextures(IEnumerable<ModelImage> images)
    {
        using var spriteBatch = new SpriteBatch(_device);
        foreach (var group in images.Chunk(ImagesAtOnce))
        {
            var decoded = new DecodedImage?[group.Length];
            var errors = new string?[group.Length];
            Parallel.For(0, group.Length, i =>
            {
                try
                {
                    decoded[i] = TextureLoader.Decode(group[i]);
                }
                catch (Exception exception)
                {
                    // shows the model without this image, because the decoder throws many kinds of exception on a file it does not know
                    errors[i] = $"Texture not read: {Path.GetFileName(group[i].Name)} ({exception.Message})";
                }
            });
            _warnings.AddRange(errors.OfType<string>());

            for (var i = 0; i < group.Length; i++)
            {
                if (decoded[i] is { } image)
                {
                    _textures[group[i]] = TextureLoader.Upload(_device, spriteBatch, image);
                    if (image.IsCutout)
                    {
                        _cutouts.Add(group[i]);
                    }
                }
            }
        }
    }

    private sealed class PartBuffers : IDisposable
    {
        private readonly ModelVertex[] _skinned;
        private readonly Vector3 _center;

        public PartBuffers(GraphicsDevice device, ModelPart part)
        {
            Part = part;
            _center = part.Vertices.Aggregate(Vector3.Zero, (sum, vertex) => sum + vertex.Position) / Math.Max(1, part.Vertices.Length);
            Vertices = part.IsSkinned
                ? new DynamicVertexBuffer(device, typeof(ModelVertex), part.Vertices.Length, BufferUsage.WriteOnly)
                : new VertexBuffer(device, typeof(ModelVertex), part.Vertices.Length, BufferUsage.WriteOnly);
            Vertices.SetData(part.Vertices);
            Indices = new IndexBuffer(device, IndexElementSize.ThirtyTwoBits, part.Indices.Length, BufferUsage.WriteOnly);
            Indices.SetData(part.Indices);
            _skinned = part.IsSkinned ? new ModelVertex[part.Vertices.Length] : [];
        }

        public ModelPart Part { get; }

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

        public void Update(Matrix[] nodes)
        {
            if (Vertices is DynamicVertexBuffer dynamicVertices)
            {
                ModelScene.Skin(Part, nodes, _skinned);
                dynamicVertices.SetData(_skinned, 0, _skinned.Length, SetDataOptions.Discard);
            }
        }

        public void Dispose()
        {
            Vertices.Dispose();
            Indices.Dispose();
        }
    }
}
