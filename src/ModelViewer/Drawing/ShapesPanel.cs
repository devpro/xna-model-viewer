using Microsoft.Xna.Framework;
using ModelViewer.Scene;

namespace ModelViewer.Drawing;

/// <summary>
/// Lists the other shapes of a model, such as a smile, with a slider for each one. It is under the list of the parts.
/// </summary>
public sealed class ShapesPanel
{
    private const int Margin = 12;
    private const int RowHeight = 20;
    private const int TitleHeight = 48;
    private const int TrackLeft = 160;
    private const int TrackWidth = PartsPanel.Width - TrackLeft - Margin;
    private const int TrackHeight = 4;

    // leaves the most of the window to the parts, because a face can have fifty shapes
    private const int MaxRows = 8;
    private const float LargestShare = 0.4f;

    private static readonly Color s_track = new(58, 56, 54);
    private static readonly Color s_handle = new(150, 134, 112);
    private static readonly Color s_changed = new(214, 170, 90);

    private readonly string[] _names;
    private readonly (int Part, int Shape)[][] _targets;
    private readonly float[] _weights;
    private readonly float?[] _chosen;
    private int _first;

    public ShapesPanel(ModelScene scene)
    {
        // moves the shapes that have the same name together, because the teeth follow the smile of the head
        var groups = scene.Parts
            .SelectMany((part, p) => part.Morphs.Select((morph, m) => (morph.Name, Target: (p, m))))
            .GroupBy(shape => shape.Name, shape => shape.Target)
            .ToList();
        _names = [.. groups.Select(group => group.Key)];
        _targets = [.. groups.Select(group => group.ToArray())];
        _weights = new float[_names.Length];
        _chosen = new float?[_names.Length];
    }

    public IReadOnlyList<string> Names => _names;

    /// <summary>
    /// Gets or sets the shape under the mouse.
    /// </summary>
    public int? Pointed { get; set; }

    /// <summary>
    /// Gets the height that the panel takes at the bottom of the parts, which is zero for a model without other shapes.
    /// </summary>
    public int GetHeight(int height)
    {
        return _names.Length == 0 ? 0 : TitleHeight + (CountRows(height) * RowHeight) + (Margin / 2);
    }

    /// <summary>
    /// Replaces the weights of the file and of the animation with the ones that the sliders ask for.
    /// </summary>
    public void Apply(float[][] weights)
    {
        for (var i = 0; i < _names.Length; i++)
        {
            foreach (var (part, shape) in _targets[i])
            {
                weights[part][shape] = _chosen[i] ?? weights[part][shape];
            }

            var (firstPart, firstShape) = _targets[i][0];
            _weights[i] = weights[firstPart][firstShape];
        }
    }

    /// <summary>
    /// Sets a shape from a horizontal position, which is measured from the left of the panel.
    /// </summary>
    public void Drag(int index, int x)
    {
        _chosen[index] = Math.Clamp((x - TrackLeft) / (float)TrackWidth, 0, 1);
    }

    /// <summary>
    /// Gives a shape back to the file and to its animation.
    /// </summary>
    public void Release(int index)
    {
        _chosen[index] = null;
    }

    public void Scroll(int rows, int height)
    {
        _first = Math.Clamp(_first + rows, 0, Math.Max(0, _names.Length - CountRows(height)));
    }

    /// <summary>
    /// Gets the shape under a point, which is measured from the corner of the panel.
    /// </summary>
    public int? FindRow(Point point, int height)
    {
        var row = (point.Y - TitleHeight) / RowHeight;
        return point.X is >= 0 and < PartsPanel.Width && point.Y >= TitleHeight && row < CountRows(height) && _first + row < _names.Length
            ? _first + row
            : null;
    }

    public void Draw(Hud hud, int left, int top, int height)
    {
        if (_names.Length == 0)
        {
            return;
        }

        // stays in the list when the window becomes higher
        Scroll(0, height);
        hud.Rectangle(left, top, PartsPanel.Width, GetHeight(height), Color.Black * 0.55f);
        hud.Rectangle(left, top, PartsPanel.Width, RowHeight + 6, Color.Black * 0.35f);
        hud.Text(Pointed is { } pointed ? Describe(pointed) : $"Shapes: {_names.Length}", left + Margin, top + 6, Color.White);
        hud.Text("Right click: reset", left + Margin, top + 29, s_handle);
        for (var i = _first; i < Math.Min(_names.Length, _first + CountRows(height)); i++)
        {
            DrawRow(hud, i, left, top + TitleHeight + ((i - _first) * RowHeight));
        }
    }

    private string Describe(int index)
    {
        var amount = $" {_weights[index] * 100:F0}%";
        return LibraryPanel.Shorten(_names[index], PartsPanel.Width - (2 * Margin) - Hud.Measure(amount, 2)) + amount;
    }

    private void DrawRow(Hud hud, int index, int left, int y)
    {
        var color = index == Pointed || _chosen[index] is not null ? s_changed : s_handle;
        var done = (int)(TrackWidth * Math.Clamp(_weights[index], 0, 1));
        var trackTop = y + ((RowHeight - TrackHeight) / 2);
        hud.Text(LibraryPanel.Shorten(_names[index], TrackLeft - (2 * Margin)), left + Margin, y + 3, color);
        hud.Rectangle(left + TrackLeft, trackTop, TrackWidth, TrackHeight, s_track);
        hud.Rectangle(left + TrackLeft, trackTop, done, TrackHeight, color * 0.6f);
        hud.Rectangle(left + TrackLeft + done - 2, trackTop - 4, 4, TrackHeight + 8, color);
    }

    private int CountRows(int height)
    {
        return Math.Clamp(((int)(height * LargestShare) - TitleHeight) / RowHeight, 1, Math.Clamp(_names.Length, 1, MaxRows));
    }
}
