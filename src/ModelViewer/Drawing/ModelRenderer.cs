using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using ModelViewer.Scene;

namespace ModelViewer.Drawing;

/// <summary>
/// Holds one model on the graphics card and draws it.
/// </summary>
public sealed class ModelRenderer : IDisposable
{
    private readonly GraphicsDevice _device;
    private readonly BasicEffect _effect;
    private readonly List<PartBuffers> _parts;
    private readonly Dictionary<ModelImage, Texture2D> _textures = new(ReferenceEqualityComparer.Instance);
    private readonly List<string> _warnings = [];
    private readonly RasterizerState _solid = new() { CullMode = CullMode.None };
    private readonly RasterizerState _wireframe = new() { CullMode = CullMode.None, FillMode = FillMode.WireFrame };

    public ModelRenderer(GraphicsDevice device, ModelScene scene)
    {
        _device = device;
        _effect = new BasicEffect(device) { VertexColorEnabled = true };
        _effect.EnableDefaultLighting();
        _effect.SpecularColor = Vector3.Zero;
        _effect.AmbientLightColor = new Vector3(0.3f);
        // draws the transparent parts last, so that the others show through them
        _parts = [.. scene.Parts.OrderBy(part => part.Material.Opacity < 1).Select(part => new PartBuffers(device, part))];
        foreach (var image in scene.Parts.Select(part => part.Material.Image).OfType<ModelImage>().Distinct())
        {
            LoadTexture(image);
        }
    }

    /// <summary>
    /// Gets the images that the graphics card could not take.
    /// </summary>
    public IReadOnlyList<string> Warnings => _warnings;

    public void Draw(Matrix[] nodes, Matrix world, Matrix view, Matrix projection, bool isWireframe, bool hasTextures)
    {
        _device.DepthStencilState = DepthStencilState.Default;
        _device.RasterizerState = isWireframe ? _wireframe : _solid;
        _device.SamplerStates[0] = SamplerState.AnisotropicWrap;
        _effect.View = view;
        _effect.Projection = projection;
        foreach (var buffers in _parts)
        {
            var part = buffers.Part;
            var material = part.Material;
            buffers.Update(nodes);
            _effect.World = (part.IsSkinned ? Matrix.Identity : nodes[part.Node]) * world;
            _effect.DiffuseColor = material.Color;
            _effect.Alpha = material.Opacity;
            _effect.Texture = hasTextures && material.Image is { } image ? _textures.GetValueOrDefault(image) : null;
            _effect.TextureEnabled = _effect.Texture is not null;
            // ignores the alpha of the image on an opaque material, because old models keep the gloss there
            _device.BlendState = material.Opacity < 1 ? BlendState.NonPremultiplied : BlendState.Opaque;
            _device.SetVertexBuffer(buffers.Vertices);
            _device.Indices = buffers.Indices;
            foreach (var pass in _effect.CurrentTechnique.Passes)
            {
                pass.Apply();
                _device.DrawIndexedPrimitives(PrimitiveType.TriangleList, 0, 0, part.Indices.Length / 3);
            }
        }
    }

    public void Dispose()
    {
        _effect.Dispose();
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

    private void LoadTexture(ModelImage image)
    {
        try
        {
            if (image.Pixels is { } pixels)
            {
                var texture = new Texture2D(_device, image.Width, image.Height);
                texture.SetData(pixels);
                _textures[image] = texture;
                return;
            }

            using var stream = new MemoryStream(image.Data);
            _textures[image] = Texture2D.FromStream(_device, stream);
        }
        catch (Exception exception)
        {
            // shows the model without this image, because the decoder throws many kinds of exception on a file it does not know
            _warnings.Add($"Texture not read: {Path.GetFileName(image.Name)} ({exception.Message})");
        }
    }

    private sealed class PartBuffers : IDisposable
    {
        private readonly ModelVertex[] _skinned;

        public PartBuffers(GraphicsDevice device, ModelPart part)
        {
            Part = part;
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
