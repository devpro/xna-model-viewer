using System.Text.Json;
using Microsoft.Xna.Framework;
using ModelViewer.Scene;

namespace ModelViewer.Loading;

/// <summary>
/// Reads how the animations of a glTF file change its materials (KHR_animation_pointer), because Assimp leaves it out.
/// Such an animation names what it changes with a path in the JSON of the file.
/// </summary>
public sealed class GltfMaterialMoves
{
    private const string Extension = "KHR_animation_pointer";
    private const string CoatExtension = "extensions/KHR_materials_clearcoat";
    private const string SheenExtension = "extensions/KHR_materials_sheen";
    private const string FilmExtension = "extensions/KHR_materials_iridescence";
    private const string VolumeExtension = "extensions/KHR_materials_volume";
    private const string AnisotropyExtension = "extensions/KHR_materials_anisotropy";
    private const string LeafExtension = "extensions/KHR_materials_diffuse_transmission";
    private const string ScatterExtension = "extensions/KHR_materials_scatter";
    private const string SpecularExtension = "extensions/KHR_materials_specular";
    private const string TransmissionExtension = "extensions/KHR_materials_transmission";
    private const string StrengthPath = "extensions/KHR_materials_emissive_strength/emissiveStrength";

    private static readonly Dictionary<string, MaterialValue> s_values = new()
    {
        ["pbrMetallicRoughness/baseColorFactor"] = MaterialValue.Color,
        ["pbrMetallicRoughness/metallicFactor"] = MaterialValue.Metallic,
        ["pbrMetallicRoughness/roughnessFactor"] = MaterialValue.Roughness,
        ["emissiveFactor"] = MaterialValue.Emissive,
        [StrengthPath] = MaterialValue.Emissive,
        ["normalTexture/scale"] = MaterialValue.NormalScale,
        ["occlusionTexture/strength"] = MaterialValue.OcclusionStrength,
        ["alphaCutoff"] = MaterialValue.AlphaCutoff,
        [$"{CoatExtension}/clearcoatFactor"] = MaterialValue.Coat,
        [$"{CoatExtension}/clearcoatRoughnessFactor"] = MaterialValue.CoatRoughness,
        [$"{CoatExtension}/clearcoatNormalTexture/scale"] = MaterialValue.CoatNormalScale,
        [$"{SheenExtension}/sheenColorFactor"] = MaterialValue.Sheen,
        [$"{SheenExtension}/sheenRoughnessFactor"] = MaterialValue.SheenRoughness,
        [$"{FilmExtension}/iridescenceFactor"] = MaterialValue.Film,
        [$"{FilmExtension}/iridescenceIor"] = MaterialValue.FilmIor,
        [$"{FilmExtension}/iridescenceThicknessMinimum"] = MaterialValue.ThinnestFilm,
        [$"{FilmExtension}/iridescenceThicknessMaximum"] = MaterialValue.ThickestFilm,
        ["extensions/KHR_materials_ior/ior"] = MaterialValue.Ior,
        ["extensions/KHR_materials_dispersion/dispersion"] = MaterialValue.Dispersion,
        [$"{TransmissionExtension}/transmissionFactor"] = MaterialValue.Transmission,
        [$"{VolumeExtension}/thicknessFactor"] = MaterialValue.Thickness,
        [$"{VolumeExtension}/attenuationColor"] = MaterialValue.GlassColor,
        [$"{VolumeExtension}/attenuationDistance"] = MaterialValue.GlassDistance,
        [$"{AnisotropyExtension}/anisotropyStrength"] = MaterialValue.Anisotropy,
        [$"{AnisotropyExtension}/anisotropyRotation"] = MaterialValue.AnisotropyRotation,
        [$"{LeafExtension}/diffuseTransmissionFactor"] = MaterialValue.Leaf,
        [$"{LeafExtension}/diffuseTransmissionColorFactor"] = MaterialValue.LeafColor,
        [$"{ScatterExtension}/scatterStrengthFactor"] = MaterialValue.Scatter,
        [$"{ScatterExtension}/multiscatterColorFactor"] = MaterialValue.ScatterColor,
        [$"{ScatterExtension}/scatterAnisotropy"] = MaterialValue.ScatterDirection,
        [$"{SpecularExtension}/specularFactor"] = MaterialValue.Specular,
        [$"{SpecularExtension}/specularColorFactor"] = MaterialValue.SpecularColor
    };

    private static readonly Dictionary<string, MaterialMap[]> s_maps = new()
    {
        ["pbrMetallicRoughness/baseColorTexture"] = [MaterialMap.Base],
        ["pbrMetallicRoughness/metallicRoughnessTexture"] = [MaterialMap.Metal, MaterialMap.Rough],
        ["normalTexture"] = [MaterialMap.Normal],
        ["occlusionTexture"] = [MaterialMap.Occlusion],
        ["emissiveTexture"] = [MaterialMap.Emissive],
        [$"{CoatExtension}/clearcoatTexture"] = [MaterialMap.Coat],
        [$"{CoatExtension}/clearcoatRoughnessTexture"] = [MaterialMap.CoatRough],
        [$"{CoatExtension}/clearcoatNormalTexture"] = [MaterialMap.CoatNormal],
        [$"{SheenExtension}/sheenColorTexture"] = [MaterialMap.SheenColor],
        [$"{SheenExtension}/sheenRoughnessTexture"] = [MaterialMap.SheenRough],
        [$"{FilmExtension}/iridescenceTexture"] = [MaterialMap.Film],
        [$"{FilmExtension}/iridescenceThicknessTexture"] = [MaterialMap.FilmThickness],
        [$"{TransmissionExtension}/transmissionTexture"] = [MaterialMap.Transmission],
        [$"{VolumeExtension}/thicknessTexture"] = [MaterialMap.Thickness],
        [$"{AnisotropyExtension}/anisotropyTexture"] = [MaterialMap.Anisotropy],
        [$"{LeafExtension}/diffuseTransmissionTexture"] = [MaterialMap.Leaf],
        [$"{LeafExtension}/diffuseTransmissionColorTexture"] = [MaterialMap.LeafColor],
        [$"{ScatterExtension}/scatterStrengthTexture"] = [MaterialMap.Scatter],
        [$"{ScatterExtension}/multiscatterColorTexture"] = [MaterialMap.ScatterColor],
        [$"{SpecularExtension}/specularTexture"] = [MaterialMap.Specular],
        [$"{SpecularExtension}/specularColorTexture"] = [MaterialMap.SpecularColor]
    };

    private readonly GltfFile _file;
    private readonly IReadOnlyList<ModelMaterial> _materials;
    private readonly SortedSet<string> _missing = new(StringComparer.Ordinal);

    private GltfMaterialMoves(GltfFile file, IReadOnlyList<ModelMaterial> materials)
    {
        _file = file;
        _materials = materials;
    }

    /// <summary>
    /// Gives the changes of the materials for each animation, by its place in the file, and adds a warning for what is not shown.
    /// </summary>
    public static IReadOnlyDictionary<int, List<MaterialChange>> Read(GltfFile file, IReadOnlyList<ModelMaterial> materials, List<string> warnings)
    {
        try
        {
            var reader = new GltfMaterialMoves(file, materials);
            var result = reader.ReadAnimations();
            if (reader._missing.Count > 0)
            {
                warnings.Add($"The animation also changes what is not shown: {string.Join(", ", reader._missing)}");
            }

            return result;
        }
        // shows the model without these changes, because a damaged file can fail in many ways
        catch (Exception exception) when (exception is not OutOfMemoryException)
        {
            warnings.Add($"The animated materials are not read: {exception.Message}");
            return new Dictionary<int, List<MaterialChange>>();
        }
    }

    private Dictionary<int, List<MaterialChange>> ReadAnimations()
    {
        var result = new Dictionary<int, List<MaterialChange>>();
        var index = 0;
        foreach (var animation in GltfFile.Find(_file.Root, "animations")?.EnumerateArray() ?? default)
        {
            var channels = new List<MaterialChange>();
            foreach (var channel in animation.GetProperty("channels").EnumerateArray())
            {
                if (GltfFile.Find(channel, $"target/extensions/{Extension}/pointer")?.GetString() is { } pointer && !GltfNodes.IsVisibility(pointer))
                {
                    AddChannel(channels, pointer.Trim('/'), animation.GetProperty("samplers")[channel.GetProperty("sampler").GetInt32()]);
                }
            }

            result[index++] = channels;
        }

        return result;
    }

    private void AddChannel(List<MaterialChange> channels, string pointer, JsonElement sampler)
    {
        var parts = pointer.Split('/', 3);
        if (parts is not ["materials", var number, var path] || !int.TryParse(number, out var index))
        {
            _missing.Add($"{pointer[(pointer.LastIndexOf('/') + 1)..]} ({parts[0]})");
            return;
        }

        var source = _file.Root.GetProperty("materials")[index];
        var moveStart = path.IndexOf($"/extensions/{GltfFile.TransformExtension}/", StringComparison.Ordinal);
        if (moveStart >= 0 && s_maps.TryGetValue(path[..moveStart], out var maps))
        {
            if (FindMaterial(index) is { } material)
            {
                foreach (var map in maps)
                {
                    AddPlacement(channels, material, map, GltfFile.Find(source, path[..moveStart]), path[(path.LastIndexOf('/') + 1)..], sampler);
                }
            }
        }
        else if (s_values.TryGetValue(path, out var value))
        {
            if (FindMaterial(index) is { } material)
            {
                channels.Add(new ValueChange(material, value, [.. ReadKeys(sampler).Select(key => key with { Value = Complete(source, path, key.Value) })]));
            }
        }
        else
        {
            _missing.Add(Name(path));
        }
    }

    /// <summary>
    /// Gives a short name to a path, which is the one of the extension when there is one.
    /// </summary>
    private static string Name(string path)
    {
        const string prefix = "extensions/KHR_materials_";
        return path.StartsWith(prefix, StringComparison.Ordinal) ? path[prefix.Length..].Split('/')[0].Replace('_', ' ') : path[(path.LastIndexOf('/') + 1)..];
    }

    private ModelMaterial? FindMaterial(int index)
    {
        // gives nothing for a material that no part uses
        return _file.FindMaterial(index) is >= 0 and var place && place < _materials.Count ? _materials[place] : null;
    }

    private void AddPlacement(List<MaterialChange> channels, ModelMaterial material, MaterialMap map, JsonElement? texture, string property, JsonElement sampler)
    {
        var index = channels.FindIndex(channel => channel is PlacementChange placement && placement.Map == map && ReferenceEquals(placement.Material, material));
        if (index < 0)
        {
            var (isSecond, move, angle, scale) = GltfFile.ReadPlacement(texture);
            index = channels.Count;
            channels.Add(new PlacementChange(material, map, isSecond, move, angle, scale));
        }

        var current = (PlacementChange)channels[index];
        var keys = ReadKeys(sampler);
        channels[index] = property switch
        {
            "offset" => current with { Moves = ToPairs() },
            "scale" => current with { Scales = ToPairs() },
            "rotation" => current with { Angles = [.. keys.Select(key => new Key<float>(key.Time, key.Value.X))] },
            _ => throw new InvalidDataException($"unknown change of a texture, {property}")
        };

        Key<Vector2>[] ToPairs() => [.. keys.Select(key => new Key<Vector2>(key.Time, new Vector2(key.Value.X, key.Value.Y)))];
    }

    /// <summary>
    /// Adds what the viewer keeps in the same value: the strength in the color of the light.
    /// </summary>
    private static Vector4 Complete(JsonElement source, string path, Vector4 value)
    {
        switch (path)
        {
            case "emissiveFactor":
                return value * (GltfFile.Find(source, StrengthPath)?.GetSingle() ?? 1);
            case StrengthPath:
                var color = GltfFile.Find(source, "emissiveFactor") is { } factor
                    ? new Vector4(factor[0].GetSingle(), factor[1].GetSingle(), factor[2].GetSingle(), 0)
                    : Vector4.Zero;
                return color * value.X;
            default:
                return value;
        }
    }

    private List<Key<Vector4>> ReadKeys(JsonElement sampler)
    {
        var times = _file.ReadAccessor(sampler.GetProperty("input").GetInt32());
        var values = _file.ReadAccessor(sampler.GetProperty("output").GetInt32());
        var interpolation = GltfFile.Find(sampler, "interpolation")?.GetString() ?? "LINEAR";
        // has a tangent before and after each value of a curve. The viewer goes straight from one value to the next, as Assimp does.
        var isCurve = interpolation == "CUBICSPLINE";
        if (times.Count == 0 || values.Count != times.Count * (isCurve ? 3 : 1))
        {
            throw new InvalidDataException("the keys have no value each");
        }

        var keys = new List<Key<Vector4>>();
        for (var i = 0; i < times.Count; i++)
        {
            var time = times[i].X;
            if (!float.IsFinite(time) || (i > 0 && time < times[i - 1].X))
            {
                throw new InvalidDataException("the times of the keys are not in order");
            }

            if (interpolation == "STEP" && i > 0)
            {
                // holds the value until the next key
                keys.Add(new Key<Vector4>(time, keys[^1].Value));
            }

            keys.Add(new Key<Vector4>(time, values[isCurve ? (i * 3) + 1 : i]));
        }

        return keys;
    }
}
