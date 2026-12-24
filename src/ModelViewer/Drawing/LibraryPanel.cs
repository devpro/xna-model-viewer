using Microsoft.Xna.Framework;
using ModelViewer.Loading;

namespace ModelViewer.Drawing;

/// <summary>
/// A line of the panel: a pack, or a model of the current pack.
/// </summary>
public readonly record struct LibraryRow(bool IsPack, int Index);

/// <summary>
/// Lists every pack on the left of the window, and the models of the current one under them.
/// </summary>
public static class LibraryPanel
{
    public const int Width = 320;

    private const int TextScale = 2;
    private const int Margin = 12;
    private const int RowHeight = 20;
    private const int TitleHeight = 32;
    private const int SearchHeight = 34;

    private static readonly Color s_selected = new(255, 196, 64);

    /// <summary>
    /// Gets the first line on the screen, so that the selected one stays in the middle of a long list.
    /// </summary>
    public static int GetFirstRow(int selected, int count, int visible)
    {
        return Math.Clamp(selected - (visible / 2), 0, Math.Max(0, count - visible));
    }

    public static bool IsOverSearch(Point point)
    {
        return point.X >= 0 && point.X < Width && point.Y >= 0 && point.Y < SearchHeight;
    }

    /// <summary>
    /// Gets the line under a point, or nothing outside of the two lists.
    /// </summary>
    public static LibraryRow? FindRow(Point point, ModelLibrary library, int height)
    {
        if (point.X < 0 || point.X >= Width)
        {
            return null;
        }

        var (packs, models) = Arrange(library, height);
        return packs.Find(point.Y) is { } pack ? new LibraryRow(true, pack)
            : models.Find(point.Y) is { } model ? new LibraryRow(false, model)
            : null;
    }

    public static void Draw(Hud hud, ModelLibrary library, bool isTyping, int height)
    {
        hud.Rectangle(0, 0, Width, height, Color.Black * 0.35f);
        DrawSearch(hud, library.Filter, isTyping);
        if (library.Pack is not { } current)
        {
            hud.Text("No match", Margin, SearchHeight + Margin, Color.LightGray);
            return;
        }

        var (packs, models) = Arrange(library, height);
        DrawTitle(hud, library.Filter.Length > 0 ? $"Found: {library.Packs.Sum(pack => pack.Files.Count)} models" : $"Library: {library.Packs.Count} packs", packs);
        DrawRows(hud, packs, i => library.Packs[i].Name, i => $"{library.Packs[i].Files.Count}");
        DrawTitle(hud, $"{current.Name}: {current.Files.Count} models", models);
        DrawRows(hud, models, i => Path.GetFileName(current.Files[i]), _ => "");
    }

    public static string Shorten(string text, int width = Width - (2 * Margin))
    {
        var length = Hud.CountCharacters(width, TextScale);
        return text.Length <= length ? text : $"{text[..(length - 2)]}..";
    }

    private static (Section Packs, Section Models) Arrange(ModelLibrary library, int height)
    {
        // gives the packs half of the panel at most, so that the models always have room
        var visiblePacks = Math.Clamp(((height / 2) - SearchHeight - TitleHeight) / RowHeight, 1, Math.Max(1, library.Packs.Count));
        var packs = new Section(SearchHeight + TitleHeight, visiblePacks, library.PackIndex, library.Packs.Count);
        var top = packs.Bottom + TitleHeight + 8;
        var models = new Section(top, Math.Max(1, (height - top) / RowHeight), library.FileIndex, library.Pack?.Files.Count ?? 0);
        return (packs, models);
    }

    private static void DrawSearch(Hud hud, string filter, bool isTyping)
    {
        hud.Rectangle(8, 6, Width - 16, SearchHeight - 10, isTyping ? s_selected : new Color(90, 90, 94));
        hud.Rectangle(10, 8, Width - 20, SearchHeight - 14, new Color(24, 22, 22));
        // shows the end of a long text, where the letters are added
        var length = Hud.CountCharacters(Width - 40, TextScale) - 1;
        var text = filter.Length > length ? filter[^length..] : filter;
        var isHint = filter.Length == 0 && !isTyping;
        hud.Text(isHint ? "F: find a model" : isTyping ? $"{text}_" : text, 16, 11, isHint ? Color.Gray : s_selected);
    }

    private static void DrawTitle(Hud hud, string text, Section section)
    {
        hud.Rectangle(0, section.Top - TitleHeight, Width, TitleHeight - 6, Color.Black * 0.35f);
        hud.Text(Shorten(text), Margin, section.Top - TitleHeight + 6, Color.White);
    }

    private static void DrawRows(Hud hud, Section section, Func<int, string> getName, Func<int, string> getDetail)
    {
        for (var i = section.First; i < Math.Min(section.Count, section.First + section.Visible); i++)
        {
            var y = section.Top + ((i - section.First) * RowHeight);
            var isSelected = i == section.Selected;
            if (isSelected)
            {
                hud.Rectangle(0, y, Width, RowHeight, s_selected * 0.25f);
                hud.Rectangle(0, y, 4, RowHeight, s_selected);
            }

            var color = isSelected ? s_selected : Color.LightGray;
            var detail = getDetail(i);
            var detailWidth = detail.Length > 0 ? Hud.Measure(detail, TextScale) + Margin : 0;
            hud.Text(Shorten(getName(i), Width - (2 * Margin) - detailWidth), Margin, y + 3, color);
            hud.Text(detail, Width - detailWidth, y + 3, color * 0.7f);
        }
    }

    private readonly record struct Section(int Top, int Visible, int Selected, int Count)
    {
        public int First => GetFirstRow(Selected, Count, Visible);

        public int Bottom => Top + (Visible * RowHeight);

        public int? Find(int y)
        {
            var index = First + ((y - Top) / RowHeight);
            return y >= Top && y < Bottom && index < Count ? index : null;
        }
    }
}
