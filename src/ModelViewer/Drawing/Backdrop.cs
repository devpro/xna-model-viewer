using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;

namespace ModelViewer.Drawing;

/// <summary>
/// Fills the window with a soft gradient, on which both dark and light models stand out.
/// </summary>
public sealed class Backdrop(GraphicsDevice device) : IDisposable
{
    private static readonly Color s_top = new(38, 44, 58);
    private static readonly Color s_bottom = new(104, 114, 132);

    // covers the window without any matrix, because its corners are the ones of the screen space
    private static readonly VertexPositionColor[] s_corners =
    [
        new(new Vector3(-1, 1, 0), s_top), new(new Vector3(1, 1, 0), s_top),
        new(new Vector3(-1, -1, 0), s_bottom), new(new Vector3(1, -1, 0), s_bottom)
    ];

    private readonly BasicEffect _effect = new(device) { VertexColorEnabled = true };

    public void Draw()
    {
        device.BlendState = BlendState.Opaque;
        device.DepthStencilState = DepthStencilState.None;
        device.RasterizerState = RasterizerState.CullNone;
        foreach (var pass in _effect.CurrentTechnique.Passes)
        {
            pass.Apply();
            device.DrawUserPrimitives(PrimitiveType.TriangleStrip, s_corners, 0, 2);
        }
    }

    public void Dispose()
    {
        _effect.Dispose();
    }
}
