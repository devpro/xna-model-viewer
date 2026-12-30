using System.Runtime.InteropServices;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using SkiaSharp;

namespace Showroom.Drawing;

public enum LineKind
{
    Title,
    Subtitle,
    Heading,
    Text,
    Small,
    Item,
    Chosen,
    Space
}

public sealed record PanelLine(LineKind Kind, string Text = "", string Value = "");

/// <summary>
/// Writes text on one flat color, at the size of the screen, so that it stays sharp on a large one.
/// </summary>
public sealed class TextPanel : IDisposable
{
    private const float Padding = 26;

    private static readonly SKColor s_back = new(16, 19, 26, 236);
    private static readonly SKColor s_plain = new(222, 226, 232);
    private static readonly SKColor s_soft = new(158, 168, 182);
    private static readonly SKColor s_warm = new(240, 196, 120);
    private static readonly SKColor s_chosen = new(52, 66, 90);
    private static readonly SKTypeface s_normal = Find(SKFontStyle.Normal);
    private static readonly SKTypeface s_bold = Find(SKFontStyle.Bold);

    private Texture2D? _texture;
    private string _key = "";

    public Texture2D? Texture => _texture;

    /// <summary>
    /// Writes the lines again, only when they changed.
    /// </summary>
    public void Update(GraphicsDevice device, IReadOnlyList<PanelLine> lines, float width, float scale)
    {
        var key = $"{width}|{scale}|{string.Join('\n', lines)}";
        if (key == _key)
        {
            return;
        }

        _key = key;
        _texture?.Dispose();
        _texture = null;
        if (lines.Count == 0)
        {
            return;
        }

        var rows = lines.SelectMany(line => Wrap(line, width)).ToList();
        var height = (Padding * 2) + rows.Sum(row => GetHeight(row.Kind));
        var info = new SKImageInfo((int)(width * scale), (int)(height * scale), SKColorType.Rgba8888, SKAlphaType.Premul);
        using var bitmap = new SKBitmap(info);
        using (var canvas = new SKCanvas(bitmap))
        {
            canvas.Clear(SKColors.Transparent);
            canvas.Scale(scale);
            using var paint = new SKPaint { IsAntialias = true, Color = s_back };
            canvas.DrawRoundRect(new SKRect(0, 0, width, height), 10, 10, paint);
            var y = Padding;
            foreach (var row in rows)
            {
                var size = GetHeight(row.Kind);
                using var font = GetFont(row.Kind);
                if (row.Kind == LineKind.Chosen)
                {
                    paint.Color = s_chosen;
                    canvas.DrawRoundRect(new SKRect(Padding - 12, y, width - Padding + 12, y + size), 6, 6, paint);
                }

                paint.Color = GetColor(row.Kind);
                var baseline = y + ((size + (font.Size * 0.7f)) / 2);
                canvas.DrawText(row.Text, Padding, baseline, SKTextAlign.Left, font, paint);
                if (row.Value.Length > 0)
                {
                    canvas.DrawText(row.Value, width - Padding, baseline, SKTextAlign.Right, font, paint);
                }

                y += size;
            }
        }

        _texture = new Texture2D(device, info.Width, info.Height);
        var pixels = new byte[info.BytesSize];
        Marshal.Copy(bitmap.GetPixels(), pixels, 0, pixels.Length);
        _texture.SetData(pixels);
    }

    public void Dispose()
    {
        _texture?.Dispose();
    }

    private static SKTypeface Find(SKFontStyle style)
    {
        return new[] { "Segoe UI", "Noto Sans", "DejaVu Sans" }.Select(name => SKFontManager.Default.MatchFamily(name, style)).FirstOrDefault(face => face is not null) ?? SKTypeface.Default;
    }

    private static SKFont GetFont(LineKind kind)
    {
        var (face, size) = kind switch
        {
            LineKind.Title => (s_bold, 34f),
            LineKind.Subtitle => (s_normal, 19f),
            LineKind.Heading => (s_bold, 20f),
            LineKind.Small => (s_normal, 15f),
            _ => (s_normal, 18f)
        };
        return new SKFont(face, size) { Subpixel = true, Edging = SKFontEdging.Antialias };
    }

    private static float GetHeight(LineKind kind) => kind switch
    {
        LineKind.Title => 44,
        LineKind.Heading => 32,
        LineKind.Item or LineKind.Chosen => 30,
        LineKind.Small => 21,
        LineKind.Space => 14,
        _ => 26
    };

    private static SKColor GetColor(LineKind kind) => kind switch
    {
        LineKind.Heading => s_warm,
        LineKind.Subtitle or LineKind.Small => s_soft,
        _ => s_plain
    };

    private static IEnumerable<PanelLine> Wrap(PanelLine line, float width)
    {
        if (line.Kind is LineKind.Space or LineKind.Item or LineKind.Chosen)
        {
            yield return line;
            yield break;
        }

        using var font = GetFont(line.Kind);
        var text = "";
        foreach (var word in line.Text.Split(' '))
        {
            var longer = text.Length == 0 ? word : $"{text} {word}";
            if (text.Length > 0 && font.MeasureText(longer) > width - (Padding * 2))
            {
                yield return line with { Text = text };
                longer = word;
            }

            text = longer;
        }

        yield return line with { Text = text };
    }
}
