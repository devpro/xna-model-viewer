using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;

namespace ModelViewer.Drawing;

/// <summary>
/// Draws text and rectangles over the 3D scene, with a 5x7 pixel font that needs no asset file.
/// </summary>
public sealed class Hud : IDisposable
{
    public const int LineHeight = 10;

    private const int DesignHeight = 720;
    private const char FirstGlyph = ' ';
    private const char LastGlyph = '_';
    private const int GlyphWidth = 5;
    private const int GlyphHeight = 8;
    private const int Advance = GlyphWidth + 1;

    // holds one byte per column, with the top pixel in the lowest bit
    private const string Glyphs =
        "0000000000" + "00005F0000" + "0007000700" + "147F147F14" + "242A7F2A12" + "2313086462" + "3649562050" + "0008070300"
        + "001C224100" + "0041221C00" + "2A1C7F1C2A" + "08083E0808" + "0080703000" + "0808080808" + "0000606000" + "2010080402"
        + "3E5149453E" + "00427F4000" + "7249494946" + "2141494D33" + "1814127F10" + "2745454539" + "3C4A494931" + "4121110907"
        + "3649494936" + "464949291E" + "0000140000" + "0040340000" + "0008142241" + "1414141414" + "0041221408" + "0201590906"
        + "3E415D594E" + "7C1211127C" + "7F49494936" + "3E41414122" + "7F4141413E" + "7F49494941" + "7F09090901" + "3E41415173"
        + "7F0808087F" + "00417F4100" + "2040413F01" + "7F08142241" + "7F40404040" + "7F021C027F" + "7F0408107F" + "3E4141413E"
        + "7F09090906" + "3E4151215E" + "7F09192946" + "2649494932" + "03017F0103" + "3F4040403F" + "1F2040201F" + "3F4038403F"
        + "6314081463" + "0304780403" + "6159494D43" + "007F414100" + "0204081020" + "0041417F00" + "0402010204" + "4040404040";

    private readonly SpriteBatch _spriteBatch;
    private readonly Texture2D _pixel;
    private readonly Texture2D _font;

    public Hud(GraphicsDevice device)
    {
        _spriteBatch = new SpriteBatch(device);
        _pixel = new Texture2D(device, 1, 1);
        _pixel.SetData([Color.White]);

        var columns = Convert.FromHexString(Glyphs);
        var pixels = new Color[columns.Length * GlyphHeight];
        for (var x = 0; x < columns.Length; x++)
        {
            for (var y = 0; y < GlyphHeight; y++)
            {
                pixels[(y * columns.Length) + x] = (columns[x] >> y & 1) == 1 ? Color.White : Color.Transparent;
            }
        }

        _font = new Texture2D(device, columns.Length, GlyphHeight);
        _font.SetData(pixels);
    }

    /// <summary>
    /// Gets the size of a HUD unit in pixels. Stays a whole number, so that the font is sharp on a large screen.
    /// </summary>
    public int Scale => Math.Max(1, _spriteBatch.GraphicsDevice.Viewport.Height / DesignHeight);

    /// <summary>
    /// Gets or sets the color that white takes. Everything on the HUD is dimmed by it.
    /// </summary>
    public Color Tint { get; set; } = Color.White;

    public static int Measure(string text, int scale)
    {
        return ((text.Length * Advance) - 1) * scale;
    }

    /// <summary>
    /// Gets how many characters fit in a width.
    /// </summary>
    public static int CountCharacters(int width, int scale)
    {
        return Math.Max(1, width / (Advance * scale));
    }

    /// <summary>
    /// Cuts a text into lines, also inside a word, because a path can be longer than the window.
    /// </summary>
    public static IEnumerable<string> Wrap(string text, int width, int scale)
    {
        var length = Math.Max(1, CountCharacters(width, scale));
        var rest = text.ReplaceLineEndings(" ").Trim();
        while (rest.Length > length)
        {
            // cuts a word only when it is longer than a line, as a path often is
            var space = rest.LastIndexOf(' ', length);
            var end = space > 0 ? space : length;
            yield return rest[..end].TrimEnd();
            rest = rest[end..].TrimStart();
        }

        yield return rest;
    }

    public void Begin()
    {
        _spriteBatch.Begin(samplerState: SamplerState.PointClamp, transformMatrix: Matrix.CreateScale(Scale));
    }

    public void End()
    {
        _spriteBatch.End();
    }

    public void Rectangle(float x, float y, float width, float height, Color color)
    {
        _spriteBatch.Draw(_pixel, new Vector2(x, y), null, Dim(color), 0, Vector2.Zero, new Vector2(width, height), SpriteEffects.None, 0);
    }

    public void Text(string text, float x, float y, Color color, int scale = 2)
    {
        // follows the strength of the color, so that a text can fade with its shadow
        WriteText(text, x + scale, y + scale, Color.Black * (0.7f * color.A / byte.MaxValue), scale);
        WriteText(text, x, y, color, scale);
    }

    /// <summary>
    /// Writes without a shadow, for a dark text on a light background.
    /// </summary>
    public void PlainText(string text, float x, float y, Color color, int scale)
    {
        WriteText(text, x, y, color, scale);
    }

    public void Dispose()
    {
        _spriteBatch.Dispose();
        _pixel.Dispose();
        _font.Dispose();
    }

    private Color Dim(Color color)
    {
        return new Color(color.R * Tint.R / 255, color.G * Tint.G / 255, color.B * Tint.B / 255, color.A);
    }

    private void WriteText(string text, float x, float y, Color color, int scale)
    {
        foreach (var character in text.ToUpperInvariant())
        {
            var glyph = character is >= FirstGlyph and <= LastGlyph ? character : '?';
            var source = new Rectangle((glyph - FirstGlyph) * GlyphWidth, 0, GlyphWidth, GlyphHeight);
            _spriteBatch.Draw(_font, new Vector2(x, y), source, Dim(color), 0, Vector2.Zero, scale, SpriteEffects.None, 0);
            x += Advance * scale;
        }
    }
}
