using System.Globalization;
using System.Text.RegularExpressions;
using System.Xml.Linq;
using Microsoft.Xna.Framework;
using ModelViewer.Loading;
using ModelViewer.Scene;

namespace Showroom.Worlds;

/// <summary>
/// Builds a Roman town with the buildings, the people and the animals of 0 A.D.
/// </summary>
public sealed class ForumWorld
{
    private static readonly Vector3 s_team = new(0.5f, 0.03f, 0.03f);

    private readonly string _root;
    private readonly ImageFiles _images = new();
    private readonly World _world = new();
    private readonly Dictionary<string, ModelScene?> _meshes = [];
    private readonly Dictionary<string, ModelMaterial> _materials = [];
    private readonly Dictionary<(string, string), ModelScene> _dressed = [];
    private readonly Dictionary<(string, string), AnimationClip?> _clips = [];
    private readonly Random _random = new(7);

    private ForumWorld(string root)
    {
        _root = root;
    }

    public static World Load(string root)
    {
        var builder = new ForumWorld(root);
        builder.Build();
        return builder._world;
    }

    private void Build()
    {
        AddGround();
        // looks at the square from each side: the great temple at the end, the arch at the entrance
        Place("structures/romans/capitoline.xml", 0, -62, 0);
        Place("structures/romans/triumphal_arch.xml", 0, 48, 0);
        Place("structures/romans/civic_centre.xml", -52, -8, 90);
        Place("structures/romans/sp_pantheon.xml", 56, -22, -90);
        Place("structures/romans/temple_mars.xml", 52, 30, -90);
        Place("structures/romans/market.xml", -46, 36, 90);
        Place("structures/romans/temple_vesta.xml", -28, -52, 0);
        Place("structures/romans/amphitheater_pompeii.xml", 105, -85, 20);
        Place("structures/romans/barracks.xml", -95, -45, 90);
        Place("structures/romans/blacksmith.xml", -85, 40, 60);
        Place("structures/romans/storehouse.xml", -80, 68, 120);
        Place("structures/romans/cult_statue.xml", 0, 0, 180);
        foreach (var (x, z, turn) in new[] { (-30, 80, 0), (-55, 84, 10), (34, 80, 0), (60, 86, -10), (92, 40, -90), (95, 5, -90), (-98, 5, 90), (86, 68, -60), (-112, 70, 60), (120, 40, -90), (30, -98, 180), (-60, -92, 180) })
        {
            Place("structures/romans/house.xml", x, z, turn);
        }

        AddWalls();
        AddPlants();
        AddPeople();
        _world.WalkSpeed = 14;
        _world.Mood = new Mood
        {
            Sun = Vector3.Normalize(new Vector3(0.62f, 0.42f, 0.55f)),
            SunColor = new Vector3(3.9f, 2.9f, 1.9f),
            Zenith = new Vector3(0.12f, 0.25f, 0.55f),
            Horizon = new Vector3(0.72f, 0.62f, 0.52f),
            Ground = new Vector3(0.2f, 0.16f, 0.1f),
            Fog = new Vector3(0.66f, 0.58f, 0.5f),
            FogDensity = 0.0006f,
            FogHeight = 0.015f,
            Clouds = 0.42f,
            Beams = 0.6f,
            ShadowRange = 260,
            Exposure = 0.44f,
            ShadeRadius = 1.6f,
            Ambient = 0.9f
        };
    }

    private static string GetPath(string value) => value.Replace('\\', '/').Trim();

    private void AddGround()
    {
        var paving = GetGround("italy/paving_rome", 0.75f);
        var grass = GetGround("medit_grass_wild_2", 0.95f);
        var center = Vector2.Zero;
        _world.Props.Add(new Prop(Shapes.Ground("land", center, 900, 180, 14, GetHeight, (x, z) => Tone(x, z, 0.75f), grass), Matrix.Identity));
        _world.Props.Add(new Prop(Shapes.Ground("square", new Vector2(0, -4), 92, 40, 9, (_, _) => 0.12f, (x, z) => Tone(x, z, 0.85f), paving), Matrix.Identity));
        var road = GetGround("medit_city_pavement", 0.8f);
        _world.Props.Add(new Prop(Shapes.Ground("road", new Vector2(0, 92), 100, 20, 9, (_, _) => 0.08f, (x, z) => Tone(x, z, 0.8f), road), Matrix.CreateScale(0.14f, 1, 1)));

        static Color Tone(float x, float z, float least)
        {
            var tone = least + ((1 - least) * Shapes.Noise(x * 0.06f, z * 0.06f));
            return new Color(tone, tone, tone);
        }
    }

    // is flat in the town, with hills all around, which hide the end of the world
    private static float GetHeight(float x, float z)
    {
        var far = MathF.Max(0, MathF.Sqrt((x * x) + (z * z)) - 170);
        return MathF.Min(far * 0.35f, 60) * (0.35f + Shapes.Noise(x * 0.012f, z * 0.012f)) * MathF.Min(1, far / 60);
    }

    private ModelMaterial GetGround(string name, float roughness)
    {
        string Get(string end) => FindImage($"terrain/types/{name}{end}") ?? "";
        return new ModelMaterial(name) { BaseMap = _images.Get(Get("")), NormalMap = _images.Get(Get("_norm")), Roughness = roughness, AlphaMode = AlphaMode.Opaque };
    }

    private void AddWalls()
    {
        // closes the town to the north and the sides, as a real one
        for (var i = -3; i <= 3; i++)
        {
            Place(i is -3 or 3 ? "structures/romans/wall_tower.xml" : "structures/romans/wall_long.xml", i * 36, 138, 0);
        }

        Place("structures/romans/scout_tower.xml", 40, 124, 0);
    }

    private void AddPlants()
    {
        for (var i = -5; i <= 5; i++)
        {
            foreach (var side in new[] { -1, 1 })
            {
                if (Math.Abs(i) > 1)
                {
                    Place("flora/trees/mediterranean_cypress_tall.xml", side * 12, 58 + ((i + 5) * 7), i * 40);
                }

                if (i % 2 == 0)
                {
                    Place("props/flora/bush_hedge.xml", side * 25, -44 + ((i + 5) * 8), 90);
                    Place("flora/trees/lavender_bush_01.xml", side * 22, -40 + ((i + 5) * 8), i * 60);
                }
            }
        }

        string[] trees = ["flora/trees/pine_maritime.xml", "flora/trees/olive.xml", "flora/trees/mediterranean_cypress.xml", "flora/trees/aleppo_pine.xml", "props/flora/bush_medit_me_lush.xml", "flora/trees/poplar_lombardy.xml"];
        for (var i = 0; i < 460; i++)
        {
            var angle = _random.NextSingle() * MathHelper.TwoPi;
            var far = 105 + (MathF.Sqrt(_random.NextSingle()) * 190);
            var (x, z) = (MathF.Cos(angle) * far, MathF.Sin(angle) * far);
            // keeps the houses, the walls and the road free
            if ((MathF.Abs(x) > 14 || z < 0) && MathF.Abs(z - 138) > 10 && !_world.Props.Exists(prop => prop.Model.Bounds.Max.Y > 4 && Vector2.Distance(new Vector2(prop.Place.M41, prop.Place.M43), new Vector2(x, z)) < 13))
            {
                Place(trees[_random.Next(trees.Length)], x, z, _random.Next(360));
            }
        }
    }

    private void AddPeople()
    {
        for (var row = 0; row < 3; row++)
        {
            for (var i = 0; i < 6; i++)
            {
                var (x, z) = (-6.5f + (i * 2.6f), 22 + (row * 3));
                AddActor(row == 0 ? "units/romans/infantry_swordsman_e.xml" : "units/romans/infantry_spearman_e.xml", "Idle", _ => Matrix.CreateRotationY(MathF.PI) * Matrix.CreateTranslation(x, 0.12f, z));
            }
        }

        AddActor("units/romans/hero_infantry_swordsman_maximus.xml", "Idle", _ => Matrix.CreateTranslation(0, 0.12f, 16));
        // is a duel, with the two men face to face
        AddActor("units/romans/infantry_gladiator_swordsman.xml", "attack_melee", _ => Matrix.CreateRotationY(MathHelper.PiOver2) * Matrix.CreateTranslation(18, 0.12f, 6));
        AddActor("units/romans/infantry_swordsman_a.xml", "attack_melee", _ => Matrix.CreateRotationY(-MathHelper.PiOver2) * Matrix.CreateTranslation(20.6f, 0.12f, 6));
        string[] people = ["female_citizen", "citizen_male", "trader", "healer", "citizen_female"];
        for (var i = 0; i < 10; i++)
        {
            var (radius, phase) = (19 + (i % 4 * 3.2f), i * 0.67f);
            var sign = i % 2 == 0 ? 1 : -1;
            AddActor($"units/romans/{people[i % people.Length]}.xml", "Walk",
                time => MeadowWorld.GetWalk(phase + (sign * time * 1.55f / radius), radius) * (sign > 0 ? Matrix.Identity : Matrix.Identity) * Matrix.CreateTranslation(0, 0.12f, -6), sign < 0);
        }

        (string Name, string Clip, float X, float Z)[] animals =
            [("horse", "Idle", -26, 14), ("horse", "Idle", -28, 18), ("sheep1", "Idle", -70, 20), ("sheep1", "Walk", -72, 23), ("goat", "Idle", -68, 25), ("chicken", "Idle", -31, 26), ("chicken", "Walk", -30, 28),
             ("mastiff", "Idle", 3, 17), ("lion", "Idle", 78, -52), ("elephant_african_bush", "Walk", 84, -30), ("peacock", "Idle", 14, -30)];
        foreach (var (name, clip, x, z) in animals)
        {
            var turn = _random.NextSingle() * MathHelper.TwoPi;
            AddActor($"fauna/{name}.xml", clip, time => clip == "Walk" ? MeadowWorld.GetWalk(turn + (time * 0.18f), 4) * Matrix.CreateTranslation(x, 0.05f, z) : Matrix.CreateRotationY(turn) * Matrix.CreateTranslation(x, 0.05f, z));
        }
    }

    private void Place(string actor, float x, float z, float degrees)
    {
        var place = Matrix.CreateRotationY(MathHelper.ToRadians(degrees)) * Matrix.CreateTranslation(x, GetHeight(x, z), z);
        AddStill(actor, place, 0);
    }

    private void AddStill(string actor, Matrix place, int depth)
    {
        // stops a prop that holds itself
        if (depth > 4 || ReadActor(actor) is not { } look || GetModel(look) is not { } model)
        {
            return;
        }

        _world.Props.Add(new Prop(model, place));
        var nodes = model.ComputeMatrices([.. model.Nodes.Select(node => node.Rest)]);
        foreach (var (point, prop) in look.Props)
        {
            if (point == "root")
            {
                AddStill(prop, place, depth + 1);
            }
            else if (FindPoint(model, point) is >= 0 and var node && ReadActor(prop) is { } held && GetModel(held) is { } item)
            {
                AddStill(prop, GetStraight(item) * nodes[node] * place, depth + 1);
            }
        }
    }

    private void AddActor(string actor, string clip, Func<float, Matrix> getPlace, bool isTurned = false)
    {
        if (ReadActor(actor) is not { } look || GetModel(look) is not { } model)
        {
            return;
        }

        var items = new List<Held>();
        foreach (var (point, prop) in look.Props)
        {
            if (ReadActor(prop) is { } held && GetModel(held) is { } item)
            {
                var node = point == "root" ? 0 : FindPoint(model, point);
                if (node >= 0)
                {
                    items.Add(new Held(item, node, point == "root" ? Matrix.Invert(model.Nodes[0].Rest) : GetStraight(item)));
                }
            }
        }

        var moves = look.Moves.Where(move => move.Name.Equals(clip, StringComparison.OrdinalIgnoreCase)).ToList();
        var chosen = moves.Count > 0 ? GetClip(model, look, moves[_random.Next(moves.Count)].File) : null;
        var turn = Matrix.CreateRotationY(isTurned ? MathF.PI : 0);
        _world.Actors.Add(new Actor(model, chosen, _random.NextSingle() * 3, time => turn * getPlace(time)) { Items = items });
    }

    // takes off the turn that puts the top of a file up, because the hand that holds the item has it already
    private static Matrix GetStraight(ModelScene item) => Matrix.Invert(item.Nodes[0].Rest);

    private static int FindPoint(ModelScene model, string point)
    {
        for (var i = 0; i < model.Nodes.Count; i++)
        {
            if (model.Nodes[i].Name.Replace('_', '-').EndsWith($"prop-{point.Replace('_', '-')}", StringComparison.OrdinalIgnoreCase))
            {
                return i;
            }
        }

        return -1;
    }

    private AnimationClip? GetClip(ModelScene model, ActorLook look, string file)
    {
        if (!_clips.TryGetValue((look.Mesh, file), out var clip))
        {
            var path = Path.Combine(_root, "art/animation", file);
            if (File.Exists(path))
            {
                var moves = MoveSet.From(ModelImporter.Load(path));
                clip = moves.Clips.Count > 0 ? MoveTransfer.TryCreate(moves, model)?.Convert(moves.Clips[0]) : null;
            }

            _clips[(look.Mesh, file)] = clip;
        }

        return clip;
    }

    private ModelScene? GetModel(ActorLook look)
    {
        if (!_meshes.TryGetValue(look.Mesh, out var mesh))
        {
            var path = Path.Combine(_root, "art/meshes", look.Mesh);
            mesh = look.Mesh.EndsWith(".dae", StringComparison.Ordinal) && File.Exists(path) ? TryLoad(path) : null;
            _meshes[look.Mesh] = mesh;
        }

        if (mesh is null)
        {
            return null;
        }

        var key = $"{look.Material}|{string.Join('|', look.Images.OrderBy(image => image.Key, StringComparer.Ordinal).Select(image => $"{image.Key}={image.Value}"))}";
        if (!_dressed.TryGetValue((look.Mesh, key), out var model))
        {
            var material = GetMaterial(look, key);
            model = Shapes.Dress(mesh, _ => material);
            _dressed[(look.Mesh, key)] = model;
        }

        return model;
    }

    /// <summary>
    /// Takes off the unit of a file. The game reads the numbers only, so a house written in inches is as large as one in meters.
    /// </summary>
    public static ModelScene RestoreSize(ModelScene model, string file)
    {
        var unit = Regex.Match(file, "<unit[^>]*meter=\"([^\"]+)\"");
        if (!unit.Success || !float.TryParse(unit.Groups[1].Value, CultureInfo.InvariantCulture, out var meters) || meters <= 0 || Math.Abs(meters - 1) < 0.001f)
        {
            return model;
        }

        var scale = Matrix.CreateScale(1 / meters);
        return new ModelScene(model.Name, [.. model.Nodes.Select(node => node.Parent < 0 ? node with { Rest = node.Rest * scale } : node)], model.Parts, model.Clips, model.Warnings);
    }

    // leaves one building out, because a file that cannot be read must not close the whole town
    private static ModelScene? TryLoad(string path)
    {
        try
        {
            return RestoreSize(ModelImporter.Load(path), File.ReadAllText(path));
        }
        catch (ModelLoadException exception)
        {
            Console.Error.WriteLine(exception.Message);
            return null;
        }
    }

    private ModelMaterial GetMaterial(ActorLook look, string key)
    {
        if (_materials.TryGetValue(key, out var known))
        {
            return known;
        }

        ModelImage? Get(string name) => look.Images.TryGetValue(name, out var file) ? _images.Get(FindImage($"skins/{file}")) : null;
        var isTeam = look.Material.StartsWith("player", StringComparison.Ordinal);
        var isCut = look.Material.StartsWith("basic_trans", StringComparison.Ordinal);
        var shade = look.Material.Contains("_ao", StringComparison.Ordinal) ? Get("aoTex") : null;
        var material = new ModelMaterial(look.Mesh)
        {
            BaseMap = Get("baseTex"),
            NormalMap = look.Images.GetValueOrDefault("normTex", "").StartsWith("default", StringComparison.Ordinal) ? null : Get("normTex"),
            OcclusionMap = shade,
            Roughness = look.Mesh.StartsWith("structural", StringComparison.Ordinal) ? 0.7f : 0.62f,
            AlphaMode = isCut ? AlphaMode.Cutout : AlphaMode.Opaque,
            AlphaCutoff = 0.45f,
            Placements = shade is null ? new Dictionary<MaterialMap, MapPlacement>() : new Dictionary<MaterialMap, MapPlacement> { [MaterialMap.Occlusion] = MapPlacement.Default with { IsSecond = true } }
        };
        _materials[key] = material;
        _world.Looks[material] = new Look
        {
            Team = isTeam ? s_team : null,
            Wind = look.Material.Contains("wind", StringComparison.Ordinal) || (isCut && look.Mesh.StartsWith("gaia", StringComparison.Ordinal)) ? 1 : 0
        };
        return material;
    }

    private string? FindImage(string path)
    {
        var start = Path.Combine(_root, "art/textures", Path.ChangeExtension(path, null));
        return new[] { ".png", ".dds" }.Select(end => start + end).FirstOrDefault(File.Exists);
    }

    /// <summary>
    /// Chooses one look among those that the game allows, as it does for each new person.
    /// </summary>
    private ActorLook? ReadActor(string name)
    {
        var path = Path.Combine(_root, "art/actors", name);
        if (!File.Exists(path))
        {
            return null;
        }

        var actor = XElement.Load(path);
        // has one description for each level of quality in the newest files
        actor = actor.Name.LocalName == "qualitylevels" ? actor.Elements("actor").Last() : actor;
        var look = new ActorLook { Material = GetPath((string?)actor.Element("material") ?? "") };
        foreach (var group in actor.Elements("group"))
        {
            var variants = group.Elements("variant").ToList();
            var frequencies = variants.Select(variant => (int?)variant.Attribute("frequency") ?? 0).ToList();
            var choice = _random.Next(Math.Max(1, frequencies.Sum()));
            var index = frequencies.Sum() == 0 ? 0 : frequencies.Select((_, i) => frequencies.Take(i + 1).Sum()).ToList().FindIndex(sum => sum > choice);
            if (index < variants.Count)
            {
                AddVariant(look, variants[index]);
            }
        }

        return look.Mesh.Length > 0 ? look : null;
    }

    private void AddVariant(ActorLook look, XElement variant)
    {
        if ((string?)variant.Attribute("file") is { } file && Path.Combine(_root, "art/variants", file) is var path && File.Exists(path))
        {
            AddVariant(look, XElement.Load(path));
        }

        if ((string?)variant.Element("mesh") is { } mesh)
        {
            look.Mesh = GetPath(mesh);
        }

        foreach (var image in variant.Elements("textures").Elements("texture"))
        {
            look.Images[(string)image.Attribute("name")!] = GetPath((string)image.Attribute("file")!);
        }

        foreach (var move in variant.Elements("animations").Elements("animation").Where(move => move.Attribute("file") is not null))
        {
            look.Moves.Add(((string)move.Attribute("name")!, GetPath((string)move.Attribute("file")!)));
        }

        foreach (var prop in variant.Elements("props").Elements("prop"))
        {
            var point = (string)prop.Attribute("attachpoint")!;
            // empties the point when a later choice gives no model for it
            look.Props.RemoveAll(held => held.Point == point && point != "root");
            if ((string?)prop.Attribute("actor") is { Length: > 0 } actor)
            {
                look.Props.Add((point, GetPath(actor)));
            }
        }
    }

    private sealed class ActorLook
    {
        public string Mesh { get; set; } = "";

        public string Material { get; init; } = "";

        public Dictionary<string, string> Images { get; } = [];

        public List<(string Name, string File)> Moves { get; } = [];

        public List<(string Point, string Actor)> Props { get; } = [];
    }
}
