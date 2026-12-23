using Microsoft.Xna.Framework;
using ModelViewer.Scene;

namespace ModelViewer.Drawing;

/// <summary>
/// Lists the parts of one model on the right of the window, and remembers which ones are hidden.
/// </summary>
public sealed class PartsPanel
{
    public const int Width = 290;

    private const int TextScale = 2;
    private const int Margin = 12;
    private const int RowHeight = 20;
    private const int TitleHeight = 32;
    private const int DetailLines = 9;
    private const int DetailHeight = (DetailLines * RowHeight) + Margin;

    private static readonly Color s_pointed = new(255, 196, 64);

    private readonly ModelScene _scene;
    private readonly string[] _names;
    private readonly HashSet<ModelPart> _hidden = new(ReferenceEqualityComparer.Instance);
    private int _first;

    public PartsPanel(ModelScene scene)
    {
        _scene = scene;
        _names = NameParts(scene);
    }

    public IReadOnlyList<string> Names => _names;

    public bool HasHidden => _hidden.Count > 0;

    /// <summary>
    /// Gets or sets the version of the model on the screen, which changes what the parts are made of.
    /// </summary>
    public ModelVariant? Variant { get; set; }

    /// <summary>
    /// Gets or sets the nodes that the file shows at this moment.
    /// </summary>
    public IReadOnlyList<bool> VisibleNodes { get; set; } = [];

    /// <summary>
    /// Gets or sets the part under the mouse in the list.
    /// </summary>
    public int? Pointed { get; set; }

    public ModelPart? PointedPart => Pointed is { } index ? _scene.Parts[index] : null;

    public bool IsVisible(ModelPart part)
    {
        return !_hidden.Contains(part);
    }

    private bool IsHiddenByFile(ModelPart part)
    {
        return part.Node < VisibleNodes.Count && !VisibleNodes[part.Node];
    }

    public void Toggle(int index)
    {
        var part = _scene.Parts[index];
        if (!_hidden.Remove(part))
        {
            _hidden.Add(part);
        }
    }

    /// <summary>
    /// Shows one part alone, or everything again when it is already alone.
    /// </summary>
    public void Isolate(int index)
    {
        var part = _scene.Parts[index];
        var isAlone = IsVisible(part) && _hidden.Count == _scene.Parts.Count - 1;
        _hidden.Clear();
        if (!isAlone)
        {
            _hidden.UnionWith(_scene.Parts.Where(other => !ReferenceEquals(other, part)));
        }
    }

    public void ShowAll()
    {
        _hidden.Clear();
    }

    public void Scroll(int rows, int height)
    {
        _first = Math.Clamp(_first + rows, 0, Math.Max(0, _names.Length - CountRows(height)));
    }

    /// <summary>
    /// Gets the part under a point, which is measured from the corner of the panel.
    /// </summary>
    public int? FindRow(Point point, int height)
    {
        var row = (point.Y - TitleHeight) / RowHeight;
        return point.X is >= 0 and < Width && point.Y >= TitleHeight && row < CountRows(height) && _first + row < _names.Length
            ? _first + row
            : null;
    }

    public void Draw(Hud hud, int left, int height)
    {
        // stays in the list when the window becomes higher
        Scroll(0, height);
        hud.Rectangle(left, 0, Width, height, Color.Black * 0.35f);
        hud.Rectangle(left, 0, Width, TitleHeight - 6, Color.Black * 0.35f);
        hud.Text(HasHidden ? $"Parts: {_names.Length - _hidden.Count} of {_names.Length}" : $"Parts: {_names.Length}", left + Margin, 6, Color.White);
        for (var i = _first; i < Math.Min(_names.Length, _first + CountRows(height)); i++)
        {
            DrawRow(hud, i, left, TitleHeight + ((i - _first) * RowHeight));
        }

        var y = height - DetailHeight;
        hud.Rectangle(left, y, Width, DetailHeight, Color.Black * 0.35f);
        y += Margin / 2;
        IEnumerable<string> details = Pointed is { } pointed
            ? [LibraryPanel.Shorten(_names[pointed], Width - (2 * Margin)), .. DescribeState(_scene.Parts[pointed]), .. Describe(_scene, _scene.Parts[pointed], Variant?.Materials[pointed])]
            : ["Point at a part to see what it is made of", "", "Click: hide it", "Right click: see it alone", "Wheel: scroll"];
        foreach (var line in details.SelectMany(text => Hud.Wrap(text, Width - (2 * Margin), TextScale)).Take(DetailLines))
        {
            hud.Text(line, left + Margin, y, Color.LightGray);
            y += RowHeight;
        }
    }

    private IEnumerable<string> DescribeState(ModelPart part)
    {
        // tells why the part is missing, because a click cannot show it
        return IsHiddenByFile(part) ? ["Hidden by the file now"] : [];
    }

    /// <summary>
    /// Tells what a part is made of, one idea per line.
    /// </summary>
    public static IEnumerable<string> Describe(ModelScene scene, ModelPart part, ModelMaterial? variant = null)
    {
        var material = variant ?? part.Material;
        yield return $"{part.Indices.Length / 3} triangles";
        yield return part.IsSkinned ? $"Moved by {part.Bones.Length} bones" : $"Moved by {scene.Nodes[part.Node].Name}";
        if (!string.IsNullOrWhiteSpace(material.Name))
        {
            yield return $"Material {material.Name}";
        }

        yield return $"Metal {Measure(material.Metallic, material.MetalMap)}, rough {Measure(material.Roughness, material.RoughMap)}";
        if (material.Coat > 0)
        {
            yield return $"Varnish {Measure(material.Coat, material.CoatMap)}, rough {Measure(material.CoatRoughness, material.CoatRoughMap)}";
        }

        if (material.Sheen != Vector3.Zero)
        {
            yield return $"Fibers of a fabric, ruffled {Measure(material.SheenRoughness, material.SheenRoughMap)}";
        }

        if (material.Transmission > 0)
        {
            yield return $"Glass {Measure(material.Transmission, material.TransmissionMap)}, bends the light by {material.Ior:G3}";
        }

        if (material.Specular != 1 || material.SpecularColor != Vector3.One || (material.SpecularMap ?? material.SpecularColorMap) is not null)
        {
            yield return material.SpecularColor != Vector3.One || material.SpecularColorMap is not null
                ? $"Reflects with its own color {Measure(material.Specular, material.SpecularMap)}"
                : $"Reflects {Measure(material.Specular, material.SpecularMap)}";
        }

        if (material.IsScattering)
        {
            yield return $"Scatters light inside, as skin or wax {Measure(material.Scatter, material.ScatterMap)}";
        }

        if (material.Leaf > 0)
        {
            yield return $"Lets light through as a leaf {Measure(material.Leaf, material.LeafMap)}";
        }

        if (material.Anisotropy > 0)
        {
            yield return $"Brushed {Measure(material.Anisotropy, material.AnisotropyMap)}";
        }

        if (material.Film > 0)
        {
            var thickness = material.FilmThicknessMap is null ? $"{material.ThickestFilm:F0}" : $"{material.ThinnestFilm:F0} to {material.ThickestFilm:F0}";
            yield return $"Film of a soap bubble, {thickness} nm thick";
        }

        if (part.Morphs.Count > 0)
        {
            yield return $"Shapes: {string.Join(", ", part.Morphs.Select(morph => morph.Name))}";
        }

        if (material.AlphaMode is AlphaMode.Blend or AlphaMode.Cutout)
        {
            yield return material.AlphaMode == AlphaMode.Blend ? "See-through" : "Cut out";
        }

        (string Name, ModelImage? Image)[] maps =
        [
            ("color", material.BaseMap), ("normal", material.NormalMap), ("occlusion", material.OcclusionMap),
            ("emission", material.EmissiveMap), ("opacity", material.OpacityMap)
        ];
        var names = maps.Where(map => map.Image is not null).Select(map => map.Name).ToList();
        yield return names.Count > 0 ? $"Images: {string.Join(", ", names)}" : "No image";

        static string Measure(float value, ModelImage? map) => map is null ? $"{value * 100:F0}%" : "map";
    }

    /// <summary>
    /// Gives each part a name of its own.
    /// The name of the node comes first, because it is the one that the artist sees. The mesh is often still called Cube.125.
    /// </summary>
    private static string[] NameParts(ModelScene scene)
    {
        var names = scene.Parts.Select(part => FindName(scene.Nodes[part.Node], part)).ToArray();
        foreach (var group in Enumerable.Range(0, names.Length).GroupBy(i => names[i]).Where(group => group.Count() > 1).ToList())
        {
            var meshes = group.Select(i => scene.Parts[i].Name).ToList();
            // ignores the names that Assimp makes up for a mesh without one, such as meshes[85]-0
            var hasOwnNames = meshes.Distinct().Count() == meshes.Count && !meshes.Any(name => name.Length == 0 || name.StartsWith("meshes[", StringComparison.Ordinal));
            var number = 0;
            foreach (var i in group)
            {
                names[i] = hasOwnNames ? meshes[number] : $"{names[i]} {number + 1}";
                number++;
            }
        }

        return names;
    }

    private static string FindName(ModelNode node, ModelPart part)
    {
        // skips the root, whose name is the one of the file or of the format
        var isNodeUseful = node.Parent >= 0 && !string.IsNullOrWhiteSpace(node.Name);
        return isNodeUseful ? node.Name : string.IsNullOrWhiteSpace(part.Name) ? "Part" : part.Name;
    }

    private static int CountRows(int height)
    {
        return Math.Max(1, (height - TitleHeight - DetailHeight) / RowHeight);
    }

    private void DrawRow(Hud hud, int index, int left, int y)
    {
        var part = _scene.Parts[index];
        var isPointed = index == Pointed;
        if (isPointed)
        {
            hud.Rectangle(left, y, Width, RowHeight, s_pointed * 0.25f);
        }

        // fills the mark of a visible part, so that the state does not depend on a color only
        var color = isPointed ? s_pointed : Color.LightGray;
        hud.Rectangle(left + Margin, y + 4, 12, 12, color * 0.6f);
        if (!IsVisible(part))
        {
            hud.Rectangle(left + Margin + 2, y + 6, 8, 8, new Color(24, 22, 22));
            color *= 0.45f;
        }
        else if (IsHiddenByFile(part))
        {
            color *= 0.45f;
        }

        hud.Text(LibraryPanel.Shorten(_names[index], Width - (2 * Margin) - 20), left + Margin + 20, y + 3, color);
    }
}
