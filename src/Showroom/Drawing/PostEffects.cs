using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Showroom.Worlds;

namespace Showroom.Drawing;

/// <summary>
/// Takes the bright picture of a scene, and finishes it for the screen with PostEffects.fx.
/// </summary>
public sealed class PostEffects : IDisposable
{
    private const int GlowLevels = 6;

    private readonly GraphicsDevice _device;
    private readonly Effect _effect;
    private readonly Texture2D _white;
    private readonly Texture2D _black;
    private readonly BlendState _add = new() { ColorSourceBlend = Blend.One, ColorDestinationBlend = Blend.One, AlphaSourceBlend = Blend.One, AlphaDestinationBlend = Blend.Zero };
    private readonly RenderTarget2D[] _glow = new RenderTarget2D[GlowLevels];
    private RenderTarget2D? _picture;
    private RenderTarget2D? _shade;
    private RenderTarget2D? _softShade;
    private RenderTarget2D? _beams;

    public PostEffects(GraphicsDevice device)
    {
        _device = device;
        _effect = new Effect(device, ReadShader("PostEffects.mgfxo"));
        _white = CreatePixel(Color.White);
        _black = CreatePixel(Color.Black);
    }

    /// <summary>
    /// Gets the two triangles that cover a target.
    /// </summary>
    public static VertexPositionTexture[] Full { get; } =
    [
        new(new Vector3(-1, 1, 0), Vector2.Zero), new(new Vector3(1, 1, 0), Vector2.UnitX), new(new Vector3(-1, -1, 0), Vector2.UnitY), new(new Vector3(1, -1, 0), Vector2.One)
    ];

    public static byte[] ReadShader(string name)
    {
        using var stream = typeof(PostEffects).Assembly.GetManifestResourceStream(name)!;
        using var memory = new MemoryStream();
        stream.CopyTo(memory);
        return memory.ToArray();
    }

    /// <summary>
    /// Sends the next draws to a picture with colors above one.
    /// </summary>
    public void Begin(int width, int height, Quality quality)
    {
        var (w, h) = (Math.Max(1, (int)(width * quality.Scale)), Math.Max(1, (int)(height * quality.Scale)));
        if (_picture is null || _picture.Width != w || _picture.Height != h || _picture.MultiSampleCount != quality.Samples)
        {
            FreeTargets();
            _picture = new RenderTarget2D(_device, w, h, false, SurfaceFormat.HalfVector4, DepthFormat.Depth24, quality.Samples, RenderTargetUsage.DiscardContents);
            _shade = Create(quality.HasShade ? w / 2 : 1, quality.HasShade ? h / 2 : 1, SurfaceFormat.Color);
            _softShade = Create(_shade.Width, _shade.Height, SurfaceFormat.Color);
            _beams = Create(w / 4, h / 4, SurfaceFormat.HalfVector4);
            for (var i = 0; i < GlowLevels; i++)
            {
                _glow[i] = Create(w >> (i + 1), h >> (i + 1), SurfaceFormat.HalfVector4);
            }
        }

        FreeTextures();
        _device.SetRenderTarget(_picture);
        _device.Clear(Color.Black);
    }

    /// <summary>
    /// Finishes the picture and draws it on the target, or on the window without one.
    /// </summary>
    public void End(Mood mood, Matrix view, Matrix projection, float zoomX, float zoomY, float fade, bool hasShade, RenderTarget2D? target)
    {
        _device.DepthStencilState = DepthStencilState.None;
        _device.RasterizerState = RasterizerState.CullNone;
        _device.BlendState = BlendState.Opaque;
        var p = _effect.Parameters;
        p["Zoom"].SetValue(new Vector2(zoomX, zoomY));
        if (hasShade)
        {
            p["ShadeRadius"].SetValue(mood.ShadeRadius);
            p["ShadeStrength"].SetValue(1.5f);
            p["Depths"].SetValue(_picture);
            Pass("ShadeCorners", _shade!, _shade!);
            p["Depths"].SetValue(_picture);
            p["Shade"].SetValue(_shade);
            Pass("BlurShade", _softShade!, _shade!);
        }

        var hasBeams = false;
        var eye = Matrix.Invert(view);
        var place = Vector4.Transform(new Vector4(eye.Translation + (mood.Sun * 1000), 1), view * projection);
        if (mood.Beams > 0 && place.W > 0)
        {
            var sun = new Vector2((place.X / place.W * 0.5f) + 0.5f, 0.5f - (place.Y / place.W * 0.5f));
            var strength = mood.Beams * MathHelper.Clamp(Vector3.Dot(eye.Forward, mood.Sun) * 1.5f, 0, 1);
            hasBeams = strength > 0.01f && Vector2.Distance(sun, new Vector2(0.5f)) < 1.6f;
            if (hasBeams)
            {
                p["SunPlace"].SetValue(sun);
                p["BeamColor"].SetValue(mood.SunColor * 0.09f * strength);
                p["Depths"].SetValue(_picture);
                Pass("DrawBeams", _beams!, _beams!);
            }
        }

        var source = _picture!;
        foreach (var level in _glow)
        {
            p["Picture"].SetValue(source);
            Pass("Halve", level, source);
            source = level;
        }

        for (var i = GlowLevels - 1; i > 0; i--)
        {
            // keeps what the smaller picture already holds, and adds the wider light under it
            p["Picture"].SetValue(_glow[i]);
            _device.BlendState = _add;
            Pass("Enlarge", _glow[i - 1], _glow[i], isKept: true);
        }

        _device.BlendState = BlendState.Opaque;
        p["Picture"].SetValue(_picture);
        p["Shade"].SetValue(hasShade ? _softShade : _white);
        p["Beams"].SetValue(hasBeams ? _beams : _black);
        p["Glow"].SetValue(_glow[0]);
        // counts the levels that were added to each other
        p["GlowAmount"].SetValue(mood.Glow);
        p["Exposure"].SetValue(mood.Exposure * fade);
        p["Saturation"].SetValue(mood.Saturation);
        _device.SetRenderTarget(target);
        p["Texel"].SetValue(new Vector2(1f / _device.Viewport.Width, 1f / _device.Viewport.Height));
        Draw("Compose");
        FreeTextures();
    }

    public void Dispose()
    {
        FreeTargets();
        _effect.Dispose();
        _white.Dispose();
        _black.Dispose();
        _add.Dispose();
    }

    private void Pass(string technique, RenderTarget2D target, RenderTarget2D texels, bool isKept = false)
    {
        _device.SetRenderTarget(target);
        if (!isKept)
        {
            _device.Clear(Color.Black);
        }

        _effect.Parameters["Texel"].SetValue(new Vector2(1f / texels.Width, 1f / texels.Height));
        Draw(technique);
        FreeTextures();
    }

    private void Draw(string technique)
    {
        _effect.CurrentTechnique = _effect.Techniques[technique];
        _effect.CurrentTechnique.Passes[0].Apply();
        _device.DrawUserPrimitives(PrimitiveType.TriangleStrip, Full, 0, 2);
    }

    private RenderTarget2D Create(int width, int height, SurfaceFormat format)
    {
        return new RenderTarget2D(_device, Math.Max(1, width), Math.Max(1, height), false, format, DepthFormat.None, 0, RenderTargetUsage.PreserveContents);
    }

    private Texture2D CreatePixel(Color color)
    {
        var texture = new Texture2D(_device, 1, 1);
        texture.SetData([color]);
        return texture;
    }

    private void FreeTextures()
    {
        for (var i = 0; i < 16; i++)
        {
            _device.Textures[i] = null;
        }
    }

    private void FreeTargets()
    {
        foreach (var target in new[] { _picture, _shade, _softShade, _beams }.Concat(_glow))
        {
            target?.Dispose();
        }
    }
}
