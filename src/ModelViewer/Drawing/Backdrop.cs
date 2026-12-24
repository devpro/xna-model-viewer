using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;

namespace ModelViewer.Drawing;

/// <summary>
/// Fills the window with a soft gradient, on which both dark and light models stand out.
/// </summary>
public sealed class Backdrop(GraphicsDevice device) : IDisposable
{
    // covers the window without any matrix, because its corners are the ones of the screen space
    private static readonly Vector3[] s_corners = [new(-1, 1, 0), new(1, 1, 0), new(-1, -1, 0), new(1, -1, 0)];

    private readonly BasicEffect _effect = new(device) { VertexColorEnabled = true };

    public void Draw(Ambience ambience)
    {
        VertexPositionColor[] vertices =
            [.. s_corners.Select(corner => new VertexPositionColor(corner, corner.Y > 0 ? ambience.Top : ambience.Bottom))];
        device.BlendState = BlendState.Opaque;
        device.DepthStencilState = DepthStencilState.None;
        device.RasterizerState = RasterizerState.CullNone;
        foreach (var pass in _effect.CurrentTechnique.Passes)
        {
            pass.Apply();
            device.DrawUserPrimitives(PrimitiveType.TriangleStrip, vertices, 0, 2);
        }
    }

    public void Dispose()
    {
        _effect.Dispose();
    }
}
