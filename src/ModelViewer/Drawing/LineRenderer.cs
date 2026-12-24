using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using ModelViewer.Scene;

namespace ModelViewer.Drawing;

/// <summary>
/// Draws the ground and the skeleton with lines.
/// </summary>
public sealed class LineRenderer(GraphicsDevice device) : IDisposable
{
    private const int GridHalfCount = 10;

    private readonly BasicEffect _effect = new(device) { VertexColorEnabled = true };

    /// <summary>
    /// Gets the side of a square of the ground: a power of ten, so that the ground tells the size of the model.
    /// </summary>
    public static float GetGridStep(BoundingBox bounds)
    {
        var size = bounds.Max - bounds.Min;
        var largest = MathF.Max(size.X, MathF.Max(size.Y, size.Z));
        return largest > 0 ? MathF.Pow(10, MathF.Floor(MathF.Log10(largest))) : 1;
    }

    public void DrawGrid(BoundingBox bounds, Color lineColor, Matrix view, Matrix projection)
    {
        var step = GetGridStep(bounds);
        var center = (bounds.Min + bounds.Max) / 2;
        var origin = new Vector3(MathF.Round(center.X / step) * step, bounds.Min.Y, MathF.Round(center.Z / step) * step);
        var length = GridHalfCount * step;
        var vertices = new List<VertexPositionColor>();
        for (var i = -GridHalfCount; i <= GridHalfCount; i++)
        {
            // fades out far from the model, so that the ground has no visible border
            var color = new Color(lineColor, (i == 0 ? 0.6f : 0.3f) * (1 - (MathF.Abs(i) / GridHalfCount)));
            AddFadingLine(vertices, origin + new Vector3(i * step, 0, 0), new Vector3(0, 0, length), color);
            AddFadingLine(vertices, origin + new Vector3(0, 0, i * step), new Vector3(length, 0, 0), color);
        }

        Draw(vertices, Matrix.Identity, view, projection, DepthStencilState.DepthRead);
    }

    public void DrawSkeleton(ModelScene scene, Matrix[] nodes, Matrix world, Matrix view, Matrix projection)
    {
        var vertices = new List<VertexPositionColor>();
        var bones = scene.Parts.SelectMany(part => part.Bones).Select(bone => bone.Node).ToHashSet();
        foreach (var bone in bones)
        {
            var parent = scene.Nodes[bone].Parent;
            if (bones.Contains(parent))
            {
                Add(vertices, nodes[parent].Translation, nodes[bone].Translation, Color.Yellow);
            }
        }

        // ignores the depth, because the bones are inside the model
        Draw(vertices, world, view, projection, DepthStencilState.None);
    }

    public void Dispose()
    {
        _effect.Dispose();
    }

    private static void AddFadingLine(List<VertexPositionColor> vertices, Vector3 middle, Vector3 half, Color color)
    {
        foreach (var end in new[] { middle - half, middle + half })
        {
            vertices.Add(new VertexPositionColor(middle, color));
            vertices.Add(new VertexPositionColor(end, new Color(color, 0)));
        }
    }

    private static void Add(List<VertexPositionColor> vertices, Vector3 from, Vector3 to, Color color)
    {
        vertices.Add(new VertexPositionColor(from, color));
        vertices.Add(new VertexPositionColor(to, color));
    }

    private void Draw(List<VertexPositionColor> vertices, Matrix world, Matrix view, Matrix projection, DepthStencilState depth)
    {
        if (vertices.Count == 0)
        {
            return;
        }

        device.BlendState = BlendState.NonPremultiplied;
        device.DepthStencilState = depth;
        _effect.World = world;
        _effect.View = view;
        _effect.Projection = projection;
        foreach (var pass in _effect.CurrentTechnique.Passes)
        {
            pass.Apply();
            device.DrawUserPrimitives(PrimitiveType.LineList, vertices.ToArray(), 0, vertices.Count / 2);
        }
    }
}
