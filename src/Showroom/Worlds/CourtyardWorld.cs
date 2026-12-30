using Microsoft.Xna.Framework;
using ModelViewer.Loading;
using ModelViewer.Scene;

namespace Showroom.Worlds;

/// <summary>
/// Shows the courtyard of a hacienda of San Miguel de Allende, with its tables laid under the trees.
/// </summary>
public static class CourtyardWorld
{
    // starts the names of the images of the plants, which come from a library of flowers, herbs and trees
    private static readonly string[] s_plants =
    [
        "FL", "HP", "TR", "BS", "BL", "EU", "sm_leaf", "sm_hoja", "l04", "l33", "l37", "citrus", "impatiens", "elaeagnus", "quercus", "fittonia", "aglaonema", "dracaena", "ampelopsis",
        "hypoestes", "zebrina"
    ];

    // starts the names of the images of what is glazed
    private static readonly string[] s_glazed = ["plato", "ceramic", "individual", "cenicero", "fuente_azulejo", "tapa_talabera", "Maceta_"];

    public static World Load(string root)
    {
        var world = new World();
        var materials = new SharedMaterials(world);
        var bumps = ReadBumps(File.ReadLines(Path.Combine(root, "san-miguel.mtl")));
        world.Props.Add(new Prop(Shapes.Dress(ModelImporter.Load(Path.Combine(root, "san-miguel.obj")), part => Tune(part.Material, bumps, root, materials)), Matrix.Identity));
        world.WalkSpeed = 3;
        world.Mood = new Mood
        {
            // stands high enough to reach the tables over the roofs
            Sun = Vector3.Normalize(new Vector3(-0.35f, 1, 0.42f)),
            SunColor = new Vector3(7.5f, 5.9f, 4),
            Zenith = new Vector3(0.24f, 0.36f, 0.62f),
            Horizon = new Vector3(0.68f, 0.64f, 0.58f),
            Ground = new Vector3(0.62f, 0.46f, 0.3f),
            Fog = new Vector3(0.5f, 0.5f, 0.5f),
            FogDensity = 0.002f,
            Ambient = 0.5f,
            Beams = 0.3f,
            Clouds = 0.35f,
            ShadowRange = 45,
            ShadeRadius = 0.7f
        };
        return world;
    }

    /// <summary>
    /// Gives the image of the bumps of each material. The file has them as heights, but the ones named with an N hold directions.
    /// </summary>
    public static Dictionary<string, string> ReadBumps(IEnumerable<string> lines)
    {
        var bumps = new Dictionary<string, string>();
        var material = "";
        foreach (var line in lines)
        {
            var words = line.Split(' ', 2, StringSplitOptions.TrimEntries);
            if (words is ["newmtl", _])
            {
                material = words[1];
            }
            else if (words is ["map_Bump", _] && words[1].Replace('\\', '/') is var file && Path.GetFileName(file).StartsWith("N_", StringComparison.Ordinal))
            {
                bumps[material] = file;
            }
        }

        return bumps;
    }

    private static ModelMaterial Tune(ModelMaterial material, Dictionary<string, string> bumps, string root, SharedMaterials materials)
    {
        if (bumps.TryGetValue(material.Name, out var bump) && Path.Combine(root, bump) is var file && File.Exists(file))
        {
            material = material with { NormalMap = new ModelImage(file, File.ReadAllBytes(file)) };
        }

        var image = Path.GetFileName(material.BaseMap?.Name) ?? "";
        if (s_plants.Any(plant => image.StartsWith(plant, StringComparison.Ordinal)))
        {
            return materials.Get(material with { AlphaMode = AlphaMode.Cutout, AlphaCutoff = 0.4f, Roughness = 0.55f }, new Look { Wind = 0.12f });
        }

        material = material.Name switch
        {
            // makes the glasses clear, because the file has them half white
            "material_041" => material with { Color = new Vector3(0.5f), Opacity = 0.16f, Roughness = 0.04f },
            // is the water of the fountain
            "materialo" => material with { Color = new Vector3(0.02f, 0.045f, 0.04f), Opacity = 0.55f, AlphaMode = AlphaMode.Blend, Roughness = 0.04f },
            // is the cutlery, which the file has in black and in turquoise
            "material_038" or "material_040" => material with { Color = new Vector3(0.5f, 0.48f, 0.45f), Metallic = 1, Roughness = 0.22f },
            "material_035" or "material_039" or "material_042" => material with { Roughness = 0.2f },
            _ when s_glazed.Any(name => image.StartsWith(name, StringComparison.Ordinal)) => material with { Roughness = 0.3f },
            _ when image.StartsWith("piso", StringComparison.Ordinal) => material with { Roughness = 0.6f },
            _ => material with { Roughness = 0.8f }
        };
        return materials.Get(material, Look.Default);
    }
}
