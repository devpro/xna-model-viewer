using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace ModelViewer.Loading;

/// <summary>
/// Reads the versions of a model (KHR_materials_variants), such as the paints of a car, because Assimp leaves them out.
/// </summary>
public static class GltfVariants
{
    public const string Extension = "KHR_materials_variants";

    // names an image by its number in the file, in the place of its data
    private const string ImagePrefix = "gltf-image:";

    /// <summary>
    /// Gives the names of the versions, and for each one the material of each mesh. A mesh without one keeps its usual material.
    /// </summary>
    public static IReadOnlyList<(string Name, int?[] Materials)> Read(GltfFile file)
    {
        var names = GltfFile.Find(file.Root, $"extensions/{Extension}/variants")?.EnumerateArray()
            .Select((variant, i) => GltfFile.Find(variant, "name")?.GetString() is { Length: > 0 } name ? name : $"Version {i + 1}").ToList() ?? [];
        var variants = names.Select(name => (Name: name, Materials: new int?[file.Primitives.Count])).ToList();
        for (var mesh = 0; mesh < file.Primitives.Count; mesh++)
        {
            foreach (var mapping in GltfFile.Find(file.Primitives[mesh], $"extensions/{Extension}/mappings")?.EnumerateArray() ?? default)
            {
                foreach (var variant in mapping.GetProperty("variants").EnumerateArray())
                {
                    variants[variant.GetInt32()].Materials[mesh] = mapping.GetProperty("material").GetInt32();
                }
            }
        }

        return variants;
    }

    /// <summary>
    /// Writes a small glTF file where one triangle uses each of these materials, because Assimp only reads a material that is used.
    /// </summary>
    public static byte[] WriteMaterials(GltfFile file, IReadOnlyList<int> materials)
    {
        const int triangleSize = 9 * sizeof(float);
        var source = file.Root.GetProperty("materials");
        var images = new JsonArray();
        foreach (var image in GltfFile.Find(file.Root, "images")?.EnumerateArray() ?? default)
        {
            var uri = GltfFile.Find(image, "uri")?.GetString();
            var isFile = uri is not null && !uri.StartsWith("data:", StringComparison.Ordinal);
            images.Add(new JsonObject { ["uri"] = isFile ? uri : $"{ImagePrefix}{images.Count}" });
        }

        var root = new JsonObject
        {
            ["asset"] = new JsonObject { ["version"] = "2.0" },
            ["scene"] = 0,
            ["scenes"] = new JsonArray(new JsonObject { ["nodes"] = new JsonArray(0) }),
            ["nodes"] = new JsonArray(new JsonObject { ["mesh"] = 0 }),
            ["meshes"] = new JsonArray(new JsonObject
            {
                ["primitives"] = new JsonArray([.. materials.Select((_, i) => new JsonObject { ["attributes"] = new JsonObject { ["POSITION"] = 0 }, ["material"] = i })])
            }),
            ["buffers"] = new JsonArray(new JsonObject
            {
                ["byteLength"] = triangleSize,
                ["uri"] = $"data:application/octet-stream;base64,{Convert.ToBase64String(new byte[triangleSize])}"
            }),
            ["bufferViews"] = new JsonArray(new JsonObject { ["buffer"] = 0, ["byteLength"] = triangleSize }),
            ["accessors"] = new JsonArray(new JsonObject { ["bufferView"] = 0, ["componentType"] = 5126, ["count"] = 3, ["type"] = "VEC3" }),
            ["materials"] = new JsonArray([.. materials.Select(material => JsonNode.Parse(source[material].GetRawText()))]),
            ["images"] = images
        };
        foreach (var name in new[] { "extensionsUsed", "textures", "samplers" })
        {
            if (GltfFile.Find(file.Root, name) is { } element)
            {
                root[name] = JsonNode.Parse(element.GetRawText());
            }
        }

        return Encoding.UTF8.GetBytes(root.ToJsonString());
    }

    /// <summary>
    /// Gets the number of an image that <see cref="WriteMaterials"/> named, or nothing for the path of a file.
    /// </summary>
    public static int? FindImage(string path)
    {
        return path.StartsWith(ImagePrefix, StringComparison.Ordinal) ? int.Parse(path.AsSpan(ImagePrefix.Length)) : null;
    }
}
