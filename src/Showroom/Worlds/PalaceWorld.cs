using System.Runtime.InteropServices;
using System.Text.Json;
using Microsoft.Xna.Framework;
using ModelViewer.Loading;
using ModelViewer.Scene;

namespace Showroom.Worlds;

/// <summary>
/// Shows the courtyard of the palace of Sponza that Intel made again, with its curtains and its ivy.
/// </summary>
public static class PalaceWorld
{
    // gathers the candles of each cube of this size in one lamp, because no graphics card can add up ten thousand
    private const float LampCube = 2.4f;

    private static readonly string[] s_files =
        ["main_sponza/NewSponza_Main_glTF_003.gltf", "pkg_a_curtains/NewSponza_Curtains_glTF.gltf", "pkg_b_ivy/NewSponza_IvyGrowth_glTF.gltf"];

    public static World LoadDay(string root)
    {
        var world = LoadPalace(root, out var materials);
        var tree = Shapes.Dress(ModelImporter.Load(Path.Combine(root, "pkg_c_trees/NewSponza_CypressTree_glTF.gltf")), part => Tune(part.Material, materials));
        // makes the tree small enough to stand under the arches of the second floor
        world.Props.AddRange(new[] { -2.1f, 2.1f }.Select(z => new Prop(tree, Matrix.CreateScale(0.42f) * Matrix.CreateRotationY(z) * Matrix.CreateTranslation(-9.4f, 0, z))));
        return world;
    }

    /// <summary>
    /// Shows the palace at night, with the ten thousand candles that Intel hangs in the air.
    /// </summary>
    public static World LoadNight(string root)
    {
        var world = LoadPalace(root, out _);
        world.Lamps.Clear();
        var (candle, flames) = ReadCandles(world, Path.Combine(root, "pkg_d_10k_candles"));
        world.Props.AddRange(flames.Select(flame => new Prop(candle, Matrix.CreateTranslation(flame))));
        world.Lamps.AddRange(GatherLamps(flames));
        world.Mood = new Mood
        {
            SunColor = Vector3.Zero,
            ShadowStrength = 0,
            Zenith = new Vector3(0.012f, 0.02f, 0.06f),
            Horizon = new Vector3(0.05f, 0.045f, 0.07f),
            Ground = new Vector3(0.04f, 0.02f, 0.012f),
            Fog = new Vector3(0.035f, 0.02f, 0.014f),
            FogDensity = 0.004f,
            Ambient = 0.5f,
            Stars = 0.8f,
            Exposure = 1.25f,
            Glow = 0.08f,
            Saturation = 1.1f,
            ShadeRadius = 1.2f
        };
        return world;
    }

    private static World LoadPalace(string root, out SharedMaterials materials)
    {
        var world = new World();
        var shared = new SharedMaterials(world);
        materials = shared;
        var models = s_files.AsParallel().AsOrdered().Select(file => ModelImporter.Load(Path.Combine(root, file))).ToList();
        foreach (var model in models)
        {
            world.Props.Add(new Prop(Shapes.Dress(model, part => Tune(part.Material, shared)), Matrix.Identity));
            world.Lamps.AddRange(model.Parts.Where(part => part.Material.Name == "light_bulb").Select(part => CreateLamp(model, part)));
        }

        world.WalkSpeed = 5;
        world.Mood = new Mood
        {
            // stands high enough to reach the floor between the walls
            Sun = Vector3.Normalize(new Vector3(0.42f, 1, 0.16f)),
            SunColor = new Vector3(8, 6.7f, 4.9f),
            Zenith = new Vector3(0.16f, 0.32f, 0.7f),
            Horizon = new Vector3(0.55f, 0.6f, 0.68f),
            Ground = new Vector3(0.75f, 0.6f, 0.42f),
            Fog = new Vector3(0.5f, 0.5f, 0.5f),
            FogDensity = 0.002f,
            Ambient = 0.55f,
            Beams = 0.5f,
            Clouds = 0.3f,
            ShadowRange = 50,
            Exposure = 1,
            Glow = 0.05f,
            ShadeRadius = 1.2f
        };
        return world;
    }

    /// <summary>
    /// Puts a lamp in the middle of a bulb, because the lights of the file have no strength.
    /// </summary>
    public static Lamp CreateLamp(ModelScene model, ModelPart bulb)
    {
        var place = Matrix.Identity;
        for (var node = bulb.Node; node >= 0; node = model.Nodes[node].Parent)
        {
            place *= model.Nodes[node].Rest;
        }

        var box = BoundingBox.CreateFromPoints(bulb.Vertices.Select(vertex => vertex.Position));
        return new Lamp(Vector3.Transform((box.Min + box.Max) / 2, place), new Vector3(3, 1.4f, 0.4f), 6);
    }

    /// <summary>
    /// Gives one lamp for the candles of each cube, in the middle of them and as strong as all of them.
    /// </summary>
    public static List<Lamp> GatherLamps(IEnumerable<Vector3> flames)
    {
        return [.. flames.GroupBy(flame => ((int)MathF.Floor(flame.X / LampCube), (int)MathF.Floor(flame.Y / LampCube), (int)MathF.Floor(flame.Z / LampCube)))
            .Select(cube => new Lamp(cube.Aggregate((a, b) => a + b) / cube.Count(), new Vector3(0.0042f, 0.00125f, 0.00026f) * cube.Count(), 9))];
    }

    /// <summary>
    /// Reads the place of each flame, and the first candle only, because the file holds ten thousand copies of it. The flame is at the origin of the candle.
    /// </summary>
    public static (ModelScene Candle, List<Vector3> Flames) ReadCandles(World world, string folder)
    {
        using var document = JsonDocument.Parse(File.ReadAllBytes(Path.Combine(folder, "NewSponza_4_Combined_glTF.gltf")));
        var file = document.RootElement;
        // stands the axes up, as the node above the lights does
        var flames = file.GetProperty("nodes").EnumerateArray().Where(node => node.TryGetProperty("extensions", out _))
            .Select(node => node.GetProperty("translation")).Select(place => new Vector3(place[0].GetSingle(), -place[2].GetSingle(), place[1].GetSingle())).ToList();
        using var data = File.OpenRead(Path.Combine(folder, file.GetProperty("buffers")[0].GetProperty("uri").GetString()!));
        Dictionary<string, ModelMaterial> materials = new()
        {
            ["Wax_MAT"] = new ModelMaterial("Wax") { Color = new Vector3(0.95f, 0.67f, 0.45f), Emissive = new Vector3(0.1f, 0.025f, 0.004f), Roughness = 0.5f, AlphaMode = AlphaMode.Opaque },
            ["Wick_MAT"] = new ModelMaterial("Wick") { Color = Vector3.Zero, Roughness = 1, AlphaMode = AlphaMode.Opaque },
            ["Flame_MAT"] = new ModelMaterial("Flame") { Color = Vector3.Zero, Emissive = new Vector3(8, 2.9f, 0.5f), AlphaMode = AlphaMode.Opaque }
        };
        List<ModelPart> parts = [];
        foreach (var part in file.GetProperty("meshes")[0].GetProperty("primitives").EnumerateArray())
        {
            var name = file.GetProperty("materials")[part.GetProperty("material").GetInt32()].GetProperty("name").GetString()!;
            var count = file.GetProperty("accessors")[part.GetProperty("indices").GetInt32()].GetProperty("count").GetInt32() / flames.Count;
            var isShort = file.GetProperty("accessors")[part.GetProperty("indices").GetInt32()].GetProperty("componentType").GetInt32() == 5123;
            int[] indices = isShort ? [.. Read<ushort>(part.GetProperty("indices"), count).Select(index => (int)index)] : Read<int>(part.GetProperty("indices"), count);
            var positions = Read<Vector3>(part.GetProperty("attributes").GetProperty("POSITION"), indices.Max() + 1);
            var normals = Read<Vector3>(part.GetProperty("attributes").GetProperty("NORMAL"), positions.Length);
            ModelVertex[] vertices = [.. positions.Zip(normals, (position, normal) => new ModelVertex(position - flames[0], normal, Color.White, Vector2.Zero))];
            parts.Add(new ModelPart(name, 0, vertices, indices, materials[name], [], []));
            world.Looks[materials[name]] = new Look { HasShadow = false };
        }

        return (new ModelScene("candle", [new ModelNode("candle", -1, Matrix.Identity)], parts, [], []), flames);

        T[] Read<T>(JsonElement accessor, int count)
            where T : struct
        {
            var values = new T[count];
            var from = file.GetProperty("accessors")[accessor.GetInt32()];
            var view = file.GetProperty("bufferViews")[from.GetProperty("bufferView").GetInt32()];
            data.Position = GetStart(view) + GetStart(from);
            data.ReadExactly(MemoryMarshal.AsBytes(values.AsSpan()));
            return values;
        }

        static long GetStart(JsonElement element) => element.TryGetProperty("byteOffset", out var start) ? start.GetInt64() : 0;
    }

    private static ModelMaterial Tune(ModelMaterial material, SharedMaterials materials)
    {
        return material.Name switch
        {
            "light_bulb" => materials.Get(material with { Emissive = new Vector3(6, 3, 1) }, new Look { HasShadow = false }),
            "lamp_glass_01" or "glass" => materials.Get(material with { AlphaMode = AlphaMode.Blend, Opacity = 0.25f }, new Look { HasShadow = false }),
            "IvyLeaf" => materials.Get(material, new Look { Wind = 0.2f }),
            // cuts the needles out, because thousands of clear ones cannot be sorted from the back to the front
            "LeafSpring" => materials.Get(material with { AlphaMode = AlphaMode.Cutout, AlphaCutoff = 0.15f }, new Look { Wind = 0.2f }),
            _ => materials.Get(material, Look.Default)
        };
    }
}
