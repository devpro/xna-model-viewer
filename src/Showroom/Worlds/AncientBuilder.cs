using System.Globalization;
using System.Text.RegularExpressions;
using System.Xml.Linq;
using Microsoft.Xna.Framework;
using ModelViewer.Loading;
using ModelViewer.Scene;

namespace Showroom.Worlds;

/// <summary>
/// Reads the buildings, the people and the animals of 0 A.D., and puts them in a town.
/// </summary>
public abstract class AncientBuilder
{
    private readonly string _root;
    private readonly Vector3 _team;
    private readonly ImageFiles _images = new();
    private readonly Dictionary<string, ModelScene?> _meshes = [];
    private readonly Dictionary<string, ModelMaterial> _materials = [];
    private readonly Dictionary<(string, string), ModelScene> _dressed = [];
    private readonly Dictionary<(string, string), AnimationClip?> _clips = [];

    protected AncientBuilder(string root, Vector3 team)
    {
        _root = root;
        _team = team;
    }

    protected World World { get; } = new();

    protected Random Random { get; } = new(7);

    protected abstract float GetHeight(float x, float z);

    protected ModelMaterial GetGround(string name, float roughness)
    {
        string Get(string end) => FindImage($"terrain/types/{name}{end}") ?? "";
        return new ModelMaterial(name) { BaseMap = _images.Get(Get("")), NormalMap = _images.Get(Get("_norm")), Roughness = roughness, AlphaMode = AlphaMode.Opaque };
    }

    protected void Place(string actor, float x, float z, float degrees, float? height = null, string? mesh = null)
    {
        var place = Matrix.CreateRotationY(MathHelper.ToRadians(degrees)) * Matrix.CreateTranslation(x, height ?? GetHeight(x, z), z);
        AddStill(actor, place, 0, mesh);
    }

    private void AddStill(string actor, Matrix place, int depth, string? mesh = null)
    {
        // stops a prop that holds itself
        if (depth > 4 || ReadActor(actor, mesh) is not { } look || GetModel(look) is not { } model)
        {
            return;
        }

        World.Props.Add(new Prop(model, place));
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

    /// <summary>
    /// Lays a square of ground. The parts that are not wanted go under the land, so that a street follows the hills.
    /// </summary>
    protected void Lay(string ground, Vector2 center, float size, int steps, float tile, Func<float, float, bool> isWanted, float roughness = 0.85f)
    {
        World.Props.Add(new Prop(Shapes.Ground(ground, center, size, steps, tile, (x, z) => GetHeight(x, z) + (isWanted(x, z) ? 0.12f : -1.5f), GetGrey, GetGround(ground, roughness)),
            Matrix.Identity));
    }

    protected void AddSea(Vector2 center, float size, float height, Vector3 color)
    {
        var water = new ModelMaterial("sea") { Color = color, Opacity = 0.86f, AlphaMode = AlphaMode.Blend };
        World.Looks[water] = new Look { IsWater = true, HasShadow = false };
        World.Props.Add(new Prop(Shapes.Ground("sea", center, size, 8, 10, (_, _) => height, (_, _) => Color.White, water), Matrix.Identity));
    }

    protected static Color GetGrey(float x, float z)
    {
        var tone = 0.76f + (0.24f * Shapes.Noise(x * 0.06f, z * 0.06f));
        return new Color(tone, tone, tone);
    }

    /// <summary>
    /// Grows trees and low plants in a circle, and keeps them out of the buildings.
    /// </summary>
    protected void Grow(int count, Vector2 center, float least, float most, string[] trees, string[] plants, Func<float, float, bool> isFree)
    {
        var tall = World.Props.Where(prop => prop.Model.Bounds.Max.Y - prop.Model.Bounds.Min.Y > 5).Select(prop => new Vector2(prop.Place.M41, prop.Place.M43)).Distinct().ToList();
        for (var i = 0; i < count; i++)
        {
            var angle = Random.NextSingle() * MathHelper.TwoPi;
            var far = MathHelper.Lerp(least, most, MathF.Sqrt(Random.NextSingle()));
            var place = center + (new Vector2(MathF.Cos(angle), MathF.Sin(angle)) * far);
            var isTree = i % 3 == 0;
            if (!isFree(place.X, place.Y) || tall.Exists(other => Vector2.Distance(other, place) < (isTree ? 13 : 8)))
            {
                continue;
            }

            var names = isTree ? trees : plants;
            Place($"{names[Random.Next(names.Length)]}.xml", place.X, place.Y, Random.Next(360));
        }
    }

    /// <summary>
    /// Makes people walk up and down a street, one after the other, at the height of the land.
    /// </summary>
    protected void AddWalkers(int count, string[] names, Vector2 center, float half, float degrees, float width, float speed = 1.45f)
    {
        var turn = Matrix.CreateRotationY(MathHelper.ToRadians(degrees)) * Matrix.CreateTranslation(center.X, 0, center.Y);
        for (var i = 0; i < count; i++)
        {
            var start = i * half * 4 / count;
            var radius = width * (0.4f + (0.6f * (i * 5 % 7) / 6f));
            AddActor($"{names[i % names.Length]}.xml", "Walk", time => Settle(NileWorld.GetPath(start + (time * speed), half, radius) * turn));
        }
    }

    protected void AddStanding(string name, float x, float z, float degrees, string clip = "Idle", float walk = 0)
    {
        var turn = MathHelper.ToRadians(degrees);
        AddActor($"{name}.xml", clip, time => Settle((walk > 0 ? MeadowWorld.GetWalk(turn + (time * 0.7f / walk), walk) : Matrix.CreateRotationY(turn)) * Matrix.CreateTranslation(x, 0, z)));
    }

    private Matrix Settle(Matrix place)
    {
        place.M42 = GetHeight(place.M41, place.M43) + 0.12f;
        return place;
    }

    protected void AddActor(string actor, string clip, Func<float, Matrix> getPlace, bool isTurned = false)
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
        var chosen = moves.Count > 0 ? GetClip(model, look, moves[Random.Next(moves.Count)].File) : null;
        var turn = Matrix.CreateRotationY(isTurned ? MathF.PI : 0);
        World.Actors.Add(new Actor(model, chosen, Random.NextSingle() * 3, time => turn * getPlace(time)) { Items = items });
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

    private static string CleanPath(string value) => value.Replace('\\', '/').Trim();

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
        World.Looks[material] = new Look
        {
            Team = isTeam ? _team : null,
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
    /// Chooses one look among those that the game allows, as it does for each new person, or the one that has the given model.
    /// </summary>
    private ActorLook? ReadActor(string name, string? mesh = null)
    {
        var path = Path.Combine(_root, "art/actors", name);
        if (!File.Exists(path))
        {
            return null;
        }

        var actor = XElement.Load(path);
        // has one description for each level of quality in the newest files
        actor = actor.Name.LocalName == "qualitylevels" ? actor.Elements("actor").Last() : actor;
        var look = new ActorLook { Material = CleanPath((string?)actor.Element("material") ?? "") };
        foreach (var group in actor.Elements("group"))
        {
            var variants = group.Elements("variant").ToList();
            var frequencies = variants.Select(variant => (int?)variant.Attribute("frequency") ?? 0).ToList();
            var choice = Random.Next(Math.Max(1, frequencies.Sum()));
            var index = frequencies.Sum() == 0 ? 0 : frequencies.Select((_, i) => frequencies.Take(i + 1).Sum()).ToList().FindIndex(sum => sum > choice);
            var wanted = mesh is null ? -1 : variants.FindIndex(variant => ((string?)variant.Element("mesh"))?.Contains(mesh, StringComparison.Ordinal) ?? false);
            index = wanted >= 0 ? wanted : index;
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
            look.Mesh = CleanPath(mesh);
        }

        foreach (var image in variant.Elements("textures").Elements("texture"))
        {
            look.Images[(string)image.Attribute("name")!] = CleanPath((string)image.Attribute("file")!);
        }

        foreach (var move in variant.Elements("animations").Elements("animation").Where(move => move.Attribute("file") is not null))
        {
            look.Moves.Add(((string)move.Attribute("name")!, CleanPath((string)move.Attribute("file")!)));
        }

        foreach (var prop in variant.Elements("props").Elements("prop"))
        {
            var point = (string)prop.Attribute("attachpoint")!;
            // empties the point when a later choice gives no model for it
            look.Props.RemoveAll(held => held.Point == point && point != "root");
            if ((string?)prop.Attribute("actor") is { Length: > 0 } actor)
            {
                look.Props.Add((point, CleanPath(actor)));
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
