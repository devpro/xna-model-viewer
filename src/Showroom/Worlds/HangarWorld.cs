using Microsoft.Xna.Framework;
using ModelViewer.Drawing;
using ModelViewer.Loading;
using ModelViewer.Scene;
using Showroom.Loading;

namespace Showroom.Worlds;

/// <summary>
/// Shows the abandoned spaceship in its hangar, with the sun that comes in from the forest.
/// </summary>
public sealed class HangarWorld
{
    private const string Ship = "Materials/Utrim_SpaceShip/utrim_spaceship_1";
    private const string Concrete = "Materials/Utrim_Concrete/utrim_concrete_1";
    private const string Outside = "Materials/Outside";

    // repeats the images of the forest ground as often as its shader does
    private const float GroundRepeat = 10;

    private readonly string _root;
    private readonly World _world = new();
    private readonly ImageFiles _images = new();
    private readonly Dictionary<string, ModelScene> _files = [];
    private readonly Dictionary<string, ModelScene?> _models = [];
    private readonly Dictionary<string, ModelMaterial?> _materials;

    private HangarWorld(string root)
    {
        _root = root;
        _materials = CreateMaterials();
    }

    public static World Load(string root)
    {
        var builder = new HangarWorld(root);
        builder.Build();
        return builder._world;
    }

    private void Build()
    {
        foreach (var node in GodotScene.ReadNested("Scenes/Main.tscn", ReadText))
        {
            Add(node);
        }

        _world.WalkSpeed = 5;
        _world.Mood = new Mood
        {
            // shines from the place of the strong lamp that the author uses as the sun
            Sun = Vector3.Normalize(new Vector3(0.408f, 0.843f, 0.351f)),
            SunColor = new Vector3(7.5f, 7, 5.2f),
            Zenith = new Vector3(0.2f, 0.27f, 0.3f),
            Horizon = new Vector3(0.42f, 0.5f, 0.38f),
            Ground = new Vector3(0.2f, 0.17f, 0.1f),
            Fog = new Vector3(0.1f, 0.13f, 0.09f),
            FogDensity = 0.009f,
            FogHeight = 0.02f,
            Ambient = 0.16f,
            Beams = 0.8f,
            ShadowRange = 60,
            Exposure = 1,
            Glow = 0.09f,
            Saturation = 1.1f,
            ShadeRadius = 1
        };
    }

    private string? ReadText(string file)
    {
        var path = Path.Combine(_root, file);
        return File.Exists(path) ? File.ReadAllText(path) : null;
    }

    private void Add(GodotNode node)
    {
        if (node.Resource == "Models/SpaceCraftHangar.glb")
        {
            _world.Props.Add(new Prop(Shapes.Dress(GetFile(node.Resource), part => GetMaterial(part.Material.Name)!), node.Place));
        }
        else if (node.Type == "SpotLight3D" && node.Name != "SunSpot")
        {
            _world.Lamps.Add(new Lamp(node.Place.Translation, new Vector3(0.25f, 0.8f, 1.3f) * 2.5f, 26, Vector3.Normalize(node.Place.Forward), MathF.Cos(MathHelper.ToRadians(38))));
        }
        // leaves out the glass of the arcade machine, because it is as solid as the screen behind it here,
        // and the rough leaves that only block the light when the author bakes it
        else if (node.Name != "ScreenGlass" && node.Values.GetValueOrDefault("mesh")?.EndsWith("Objects_Ivy2001.res", StringComparison.Ordinal) != true && node.Values.TryGetValue("mesh", out var mesh) && mesh.EndsWith(".res", StringComparison.Ordinal) && GetModel(mesh, node.Values) is { } model)
        {
            _world.Props.Add(new Prop(model, node.Place));
            AddLamp(node, Path.GetFileNameWithoutExtension(mesh));
        }
    }

    // makes one lamp of the three or four that the author puts in each tube to bake its light
    private void AddLamp(GodotNode node, string mesh)
    {
        if (mesh == "Objects_FloorLamp")
        {
            _world.Lamps.Add(new Lamp(node.Place.Translation + new Vector3(0, 1.1f, 0), new Vector3(5, 1.7f, 0.25f), 11) { Halo = 0.45f });
        }
        else if (mesh == "Objects_CeilingLamp")
        {
            var isRed = node.Values.GetValueOrDefault("surface_material_override/1")?.Contains("Red", StringComparison.Ordinal) == true;
            var place = Vector3.Transform(new Vector3(0, -0.6f, 0), node.Place);
            _world.Lamps.Add(new Lamp(place, isRed ? new Vector3(6, 0.8f, 0.4f) : new Vector3(1.2f, 2.6f, 3.6f), 8));
        }
        else if (mesh == "Objects_ArcadeScreenRound" && node.Name == "ScreenPlane")
        {
            _world.Lamps.Add(new Lamp(Vector3.Transform(new Vector3(0, 1.3f, 0.6f), node.Place), new Vector3(0.3f, 0.6f, 1.2f), 3));
        }
    }

    // finds a mesh in the file it comes from, because Godot keeps its own copy in a format that only Godot reads
    private ModelScene? GetModel(string mesh, IReadOnlyDictionary<string, string> values)
    {
        var changes = values.Where(item => item.Key == "material_override" || item.Key.StartsWith("surface_material_override/", StringComparison.Ordinal)).OrderBy(item => item.Key, StringComparer.Ordinal).ToList();
        var key = $"{mesh}|{string.Join('|', changes.Select(item => $"{item.Key}={item.Value}"))}";
        if (_models.TryGetValue(key, out var model))
        {
            return model;
        }

        var name = Path.GetFileNameWithoutExtension(mesh);
        var cut = name.IndexOf('_', StringComparison.Ordinal);
        var file = GetFile($"Models/{name[..cut]}.glb");
        // drops the dots of Blender, as Godot does, and takes the name of the mesh too, because one of them differs from its node
        var parts = file.Parts.Where(part => new[] { file.Nodes[part.Node].Name, part.Name }.Any(known => known.Replace(".", "", StringComparison.Ordinal) == name[(cut + 1)..])).ToList();
        var dressed = new List<ModelPart>();
        for (var i = 0; i < parts.Count; i++)
        {
            var chosen = values.GetValueOrDefault("material_override") ?? values.GetValueOrDefault($"surface_material_override/{i}");
            // knows the materials inside a scene by the part that wears them
            var material = chosen?.StartsWith("SubResource", StringComparison.Ordinal) == true ? name : chosen is null ? parts[i].Material.Name : Path.GetFileNameWithoutExtension(chosen);
            if (GetMaterial(material) is not { } found)
            {
                continue;
            }

            var part = parts[i] with { Node = 0, Material = found };
            dressed.AddRange(found.Name == "Ground" ? LayGround(part) : [part]);
        }

        model = dressed.Count > 0 ? new ModelScene(name, [new ModelNode(name, -1, Matrix.Identity)], dressed, [], []) : null;
        _models[key] = model;
        return model;
    }

    private ModelScene GetFile(string file)
    {
        if (!_files.TryGetValue(file, out var model))
        {
            model = ModelImporter.Load(Path.Combine(_root, file));
            _files[file] = model;
        }

        return model;
    }

    // lays the sand then the leaves over the mud, as clear as the colors of the vertices tell
    private IEnumerable<ModelPart> LayGround(ModelPart part)
    {
        yield return Lay("Ground", _ => 1);
        yield return Lay("Sand", color => color.B / 255f);
        yield return Lay("Leaves", color => color.G / 255f);

        ModelPart Lay(string material, Func<Color, float> getWeight)
        {
            return part with
            {
                Material = GetMaterial(material)!,
                Vertices = [.. part.Vertices.Select(vertex => vertex with
                {
                    TextureCoordinate = vertex.TextureCoordinate * GroundRepeat,
                    Color = new Color(1f, 1f, 1f, MathHelper.SmoothStep(0, 1, getWeight(vertex.Color)))
                })]
            };
        }
    }

    private ModelMaterial? GetMaterial(string name)
    {
        return _materials.GetValueOrDefault(name);
    }

    private Dictionary<string, ModelMaterial?> CreateMaterials()
    {
        var ship = CreatePainted("SpaceShip", Ship, new Vector3(0.788f, 0.447f, 0.055f));
        var concrete = CreatePainted("Concrete", Concrete, new Vector3(0.427f, 0.349f, 0.251f));
        var leaf = new ModelMaterial("Vegetation")
        {
            Color = new Vector3(0.62f, 0.55f, 0.4f),
            BaseMap = Get("Materials/Vegetation/Vegetation_Albedo.png"),
            NormalMap = Get("Materials/Vegetation/Vegetation_Normal.png"),
            Roughness = 0.9f,
            AlphaMode = AlphaMode.Cutout
        };
        _world.Looks[leaf] = new Look { Wind = 0.25f };
        var cloth = new ModelMaterial("Fabric") { BaseMap = Get("Materials/Misc/Fabric_Albedo.png"), NormalMap = Get("Materials/Misc/Fabric_Normal.png"), Roughness = 0.9f, AlphaMode = AlphaMode.Opaque };
        var stickers = new ModelMaterial("Stickers") { BaseMap = Get("Materials/Misc/ArcadeStickers.png"), Roughness = 0.6f, AlphaMode = AlphaMode.Blend };
        // glows as an empty screen, because the game that the author plays there is a video
        var screen = CreateGlow("Screen", null, new Vector3(0.05f, 0.14f, 0.4f));
        return new Dictionary<string, ModelMaterial?>
        {
            ["SpaceShip_1"] = ship,
            ["utrim_spaceship_recolored"] = ship,
            ["Concrete"] = concrete,
            ["utrim_concrete_recolored"] = concrete,
            ["Vegetation"] = leaf,
            ["Cloth"] = cloth,
            ["Fabric"] = cloth,
            ["Ground"] = CreateGround("Ground", "brown_mud_leaves_01", "png", Vector3.One, AlphaMode.Opaque),
            ["Sand"] = CreateGround("Sand", "forrest_sand_01", "png", new Vector3(0.698f, 0.631f, 0.518f), AlphaMode.Blend),
            ["Leaves"] = CreateGround("Leaves", "forest_leaves_03", "jpg", new Vector3(0.89f, 0.878f, 0.8f), AlphaMode.Blend),
            ["floorLamp"] = CreateGlow("FloorLamp", "Materials/Misc/TubeLight.png", new Vector3(7, 2.6f, 0.3f)),
            ["ceilingLamp"] = CreateGlow("CeilingLamp", "Materials/Misc/TubeLight.png", new Vector3(1, 3.2f, 5)),
            ["ceilingLampRed"] = CreateGlow("RedLamp", "Materials/Misc/TubeLight.png", new Vector3(7, 0.4f, 0.1f)),
            ["ArcadeStickersMaterial"] = stickers,
            ["Objects_ArcadeScreenRound"] = screen,
            ["Objects_ArcadeScreenFlat"] = screen
        };
    }

    private ModelMaterial CreateGlow(string name, string? image, Vector3 light)
    {
        var glow = new ModelMaterial(name) { Color = Vector3.Zero, Emissive = light, EmissiveMap = Get(image), Roughness = 0.5f, AlphaMode = AlphaMode.Opaque };
        _world.Looks[glow] = new Look { HasShadow = false };
        return glow;
    }

    private ModelMaterial CreateGround(string name, string image, string normalType, Vector3 color, AlphaMode mode)
    {
        var maps = Get($"{Outside}/{image}_arm_1k.jpg");
        var ground = new ModelMaterial(name)
        {
            Color = ToLinear(color),
            BaseMap = Get($"{Outside}/{image}_diff_1k.jpg"),
            NormalMap = Get($"{Outside}/{image}_nor_gl_1k.{normalType}"),
            RoughMap = maps,
            OcclusionMap = maps,
            Roughness = 1,
            AlphaMode = mode
        };
        return ground;
    }

    // paints the surface before it is drawn, because the renderer has no color for a part of an image
    private ModelMaterial CreatePainted(string name, string start, Vector3 paint)
    {
        var (color, maps) = Paint(name, Get($"{start}_Albedo.png"), Get($"{start}_ORM.png"), Get($"{start}_HeightColorMask.png"), Get("Materials/Misc/Grunge.png"), paint);
        return new ModelMaterial(name)
        {
            BaseMap = color,
            NormalMap = Get($"{start}_NormalMap.png"),
            MetalMap = maps,
            RoughMap = maps,
            OcclusionMap = maps,
            Metallic = 1,
            Roughness = 1,
            AlphaMode = AlphaMode.Opaque
        };
    }

    private static (ModelImage? Color, ModelImage? Maps) Paint(string name, ModelImage? colorFile, ModelImage? mapFile, ModelImage? maskFile, ModelImage? dirtFile, Vector3 paint)
    {
        if (colorFile is null || mapFile is null || maskFile is null || dirtFile is null)
        {
            return (colorFile, mapFile);
        }

        var files = new[] { colorFile, mapFile, maskFile, dirtFile }.AsParallel().AsOrdered().Select(TextureLoader.Decode).ToArray();
        var (width, height) = (files[0].Width, files[0].Height);
        var (colors, maps) = (new Color[width * height], new Color[width * height]);
        Parallel.For(0, height, y =>
        {
            for (var x = 0; x < width; x++)
            {
                var (u, v) = (x / (float)width, y / (float)height);
                var (image, map, mask) = (Read(files[0], u, v), Read(files[1], u, v), Read(files[2], u, v).Y);
                // repeats the dirt four times, because the 3.7 of the author would show a line where the image starts again
                var dirt = Read(files[3], u * 4 % 1, v * 4 % 1);
                var stain = new Vector3(MathF.Pow(dirt.X, 1 / 2.2f), MathF.Pow(dirt.Y, 1 / 2.2f), MathF.Pow(dirt.Z, 1 / 2.2f));
                colors[(y * width) + x] = new Color(Vector3.Lerp(image, image * paint, mask) * stain);
                maps[(y * width) + x] = new Color(map.X, Math.Clamp((map.Y * 0.5f) + 1 - dirt.X, 0.5f, 1), map.Z);
            }
        });
        return (new ModelImage($"{name} color", [], colors, width, height), new ModelImage($"{name} maps", [], maps, width, height));

        static Vector3 Read(DecodedImage image, float u, float v)
        {
            var i = (((int)(v * image.Height) * image.Width) + (int)(u * image.Width)) * 4;
            return new Vector3(image.Pixels[i], image.Pixels[i + 1], image.Pixels[i + 2]) / 255;
        }
    }

    private static Vector3 ToLinear(Vector3 color)
    {
        return new Vector3(MathF.Pow(color.X, 2.2f), MathF.Pow(color.Y, 2.2f), MathF.Pow(color.Z, 2.2f));
    }

    private ModelImage? Get(string? file)
    {
        return file is null ? null : _images.Get(Path.Combine(_root, file));
    }
}
