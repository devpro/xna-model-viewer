using Microsoft.Xna.Framework;

namespace ModelViewer.Drawing;

/// <summary>
/// One key and what it does. It lights up while the key is down, or while its option is on.
/// </summary>
public sealed record KeyHint(string Key, string Action, bool IsLit = false);

/// <summary>
/// Draws keys as small caps along the bottom of the window.
/// </summary>
public static class KeyHints
{
    private const int TextScale = 2;
    private const int CapHeight = 24;
    private const int CapPadding = 7;
    private const int Gap = 7;
    private const int HintGap = 20;
    private const int RowHeight = CapHeight + 8;
    private const int Margin = 12;

    private static readonly Color s_lit = new(255, 196, 64);
    // keeps the caps dark, because there are many of them and they would be the brightest thing on the screen
    private static readonly Color s_cap = new(74, 74, 78);
    private static readonly Color s_capText = new(240, 240, 240);
    private static readonly Color s_litText = new(30, 26, 22);

    /// <summary>
    /// Shares the hints between rows that fit in a width.
    /// </summary>
    public static List<List<KeyHint>> Arrange(IEnumerable<KeyHint> hints, int width)
    {
        var rows = new List<List<KeyHint>> { new() };
        var used = 0;
        foreach (var hint in hints)
        {
            var length = Measure(hint);
            if (rows[^1].Count > 0 && used + HintGap + length > width)
            {
                rows.Add([]);
                used = 0;
            }

            used += length + (rows[^1].Count > 0 ? HintGap : 0);
            rows[^1].Add(hint);
        }

        return rows;
    }

    public static int GetHeight(IEnumerable<KeyHint> hints, int screenWidth)
    {
        return GetHeight(Arrange(hints, screenWidth - (2 * Margin)).Count);
    }

    public static void Draw(Hud hud, IEnumerable<KeyHint> hints, int screenWidth, int screenHeight)
    {
        var rows = Arrange(hints, screenWidth - (2 * Margin));
        var height = GetHeight(rows.Count);
        var y = screenHeight - height + (Margin / 2);
        hud.Rectangle(0, screenHeight - height, screenWidth, height, Color.Black * 0.45f);
        foreach (var row in rows)
        {
            var x = (screenWidth - row.Sum(Measure) - (HintGap * (row.Count - 1))) / 2;
            foreach (var hint in row)
            {
                DrawHint(hud, hint, x, y);
                x += Measure(hint) + HintGap;
            }

            y += RowHeight;
        }
    }

    private static int GetHeight(int rowCount)
    {
        return (rowCount * RowHeight) + Margin;
    }

    private static int GetCapWidth(KeyHint hint)
    {
        return Math.Max(CapHeight, Hud.Measure(hint.Key, TextScale) + (2 * CapPadding));
    }

    private static int Measure(KeyHint hint)
    {
        return GetCapWidth(hint) + Gap + Hud.Measure(hint.Action, TextScale);
    }

    private static void DrawHint(Hud hud, KeyHint hint, int x, int y)
    {
        var width = GetCapWidth(hint);
        var color = hint.IsLit ? s_lit : s_cap;
        // draws the side of the key under its top, and moves the top down when it is lit
        var push = hint.IsLit ? 2 : 0;
        hud.Rectangle(x, y + 3, width, CapHeight, new Color(color.ToVector3() * 0.5f));
        hud.Rectangle(x, y + push, width, CapHeight - 1, color);
        hud.PlainText(hint.Key, x + ((width - Hud.Measure(hint.Key, TextScale)) / 2), y + push + 5, hint.IsLit ? s_litText : s_capText, TextScale);
        hud.Text(hint.Action, x + width + Gap, y + 6, hint.IsLit ? s_lit : Color.White, TextScale);
    }
}
