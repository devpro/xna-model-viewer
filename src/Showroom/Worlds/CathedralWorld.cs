using Microsoft.Xna.Framework;
using ModelViewer.Loading;
using ModelViewer.Scene;

namespace Showroom.Worlds;

/// <summary>
/// Shows the cathedral of Sibenik in the evening, with the sun through the rose window and candles along the columns.
/// </summary>
public static class CathedralWorld
{
    private const float GlassPiece = 0.17f;
    private const float FloorHeight = -15.3f;

    // is how many meters one image of the stones covers
    private const float StoneSize = 3;

    // glows by itself, because light does not go through a surface here
    private static readonly Vector3[] s_glass =
    [
        new(1.5f, 0.07f, 0.04f), new(0.05f, 0.2f, 1.6f), new(1.7f, 0.75f, 0.08f), new(0.05f, 0.75f, 0.2f), new(0.5f, 0.09f, 1), new(1.5f, 1.15f, 0.6f)
    ];

    public static World Load(string root)
    {
        var world = new World();
        var materials = new SharedMaterials(world);
        var model = ModelImporter.Load(Path.Combine(root, "sibenik.obj"));
        var isGlass = model.Parts.ToLookup(part => part.Material.Name.StartsWith("staklo", StringComparison.Ordinal));
        var stones = Path.Combine(root, "..", "Intel Sponza", "main_sponza", "textures");
        var walls = new ModelScene(model.Name, model.Nodes, [.. isGlass[false].Select(part => part.Material.BaseMap is null ? part : RepairImage(part))], [], model.Warnings);
        world.Props.Add(new Prop(Shapes.Dress(walls, part => Tune(part.Material, stones, materials)), Matrix.Identity));
        world.Props.Add(new Prop(CreateGlass(world, model.Nodes, isGlass[true]), Matrix.Identity));

        // borrows the candles of another pack, because the cathedral has no lamp at all
        var candles = Path.Combine(root, "..", "Intel Sponza", "pkg_d_10k_candles");
        if (Directory.Exists(candles))
        {
            AddCandles(world, PalaceWorld.ReadCandles(world, candles).Candle, new Floor(walls));
        }

        world.WalkSpeed = 4;
        world.Mood = new Mood
        {
            // reaches the steps of the choir through the rose window
            Sun = Vector3.Normalize(new Vector3(-0.82f, 0.47f, 0.2f)),
            SunColor = new Vector3(11, 7.4f, 4.4f),
            Zenith = new Vector3(0.12f, 0.2f, 0.42f),
            Horizon = new Vector3(0.52f, 0.46f, 0.46f),
            Ground = new Vector3(0.3f, 0.25f, 0.21f),
            Fog = new Vector3(0.13f, 0.11f, 0.1f),
            FogDensity = 0.005f,
            Ambient = 0.42f,
            Beams = 0.4f,
            Glow = 0.07f,
            Clouds = 0.4f,
            ShadowRange = 45,
            ShadeRadius = 0.9f
        };
        return world;
    }

    private static ModelMaterial Tune(ModelMaterial material, string stones, SharedMaterials materials)
    {
        return materials.Get(material.Name switch
        {
            // is the lead of the windows, and the door
            "sprljci" => material with { Color = new Vector3(0.05f, 0.032f, 0.022f), Roughness = 0.55f },
            "pod" => material with { Color = Vector3.One, Roughness = 0.16f },
            "pod_tepih" => material with { Color = new Vector3(0.3f, 0.012f, 0.016f), Roughness = 0.95f },
            "stupovi" or "kamen_zid_parapet" or "rozeta" => Borrow(material, stones, "stone_01_tile", new Vector3(1.75f, 1.6f, 1.38f)),
            _ => Borrow(material, stones, "brickwall_02", new Vector3(1.7f, 1.56f, 1.36f))
        }, Look.Default);
    }

    // takes the stone of another pack, whose images are eight times as sharp, when it is there
    private static ModelMaterial Borrow(ModelMaterial material, string stones, string name, Vector3 color)
    {
        ModelImage Read(string end)
        {
            var file = Path.Combine(stones, $"{name}_{end}.png");
            return new ModelImage(file, File.ReadAllBytes(file));
        }

        return File.Exists(Path.Combine(stones, $"{name}_BaseColor.png"))
            ? material with { Color = color, BaseMap = Read("BaseColor"), NormalMap = Read("Normal"), Roughness = 0.75f }
            : material with { Roughness = 0.8f };
    }

    /// <summary>
    /// Lays the image again on the triangles where the file stretches it into lines, from the side that they face.
    /// </summary>
    public static ModelPart RepairImage(ModelPart part)
    {
        var vertices = part.Vertices.ToList();
        var indices = part.Indices.ToArray();
        for (var i = 0; i < indices.Length; i += 3)
        {
            var (a, b, c) = (vertices[indices[i]], vertices[indices[i + 1]], vertices[indices[i + 2]]);
            var normal = Vector3.Cross(b.Position - a.Position, c.Position - a.Position);
            var (u, v) = (b.TextureCoordinate - a.TextureCoordinate, c.TextureCoordinate - a.TextureCoordinate);
            var image = MathF.Abs((u.X * v.Y) - (u.Y * v.X)) * StoneSize * StoneSize;
            if (image > normal.Length() * 0.2f)
            {
                continue;
            }

            for (var corner = 0; corner < 3; corner++)
            {
                var vertex = vertices[indices[i + corner]];
                var (x, y, z) = (MathF.Abs(normal.X), MathF.Abs(normal.Y), MathF.Abs(normal.Z));
                var place = vertex.Position / StoneSize;
                var laid = y > x && y > z ? new Vector2(place.X, place.Z) : x > z ? new Vector2(place.Z, -place.Y) : new Vector2(place.X, -place.Y);
                indices[i + corner] = vertices.Count;
                vertices.Add(vertex with { TextureCoordinate = laid });
            }
        }

        return part with { Vertices = [.. vertices], Indices = indices };
    }

    private static ModelScene CreateGlass(World world, IReadOnlyList<ModelNode> nodes, IEnumerable<ModelPart> panes)
    {
        ModelMaterial[] materials =
        [
            .. s_glass.Select((color, i) => new ModelMaterial($"glass {i}") { Color = color * 0.02f, Emissive = color, Roughness = 0.1f, AlphaMode = AlphaMode.Opaque }),
            new ModelMaterial("lead") { Color = new Vector3(0.02f), Roughness = 0.6f, AlphaMode = AlphaMode.Opaque }
        ];
        foreach (var material in materials)
        {
            // lets the sun in
            world.Looks[material] = new Look { HasShadow = false };
        }

        var pieces = materials.Select(_ => new List<ModelVertex>()).ToArray();
        var node = 0;
        foreach (var pane in panes)
        {
            node = pane.Node;
            for (var i = 0; i < pane.Indices.Length; i += 3)
            {
                var (a, b, c) = (pane.Vertices[pane.Indices[i]].Position, pane.Vertices[pane.Indices[i + 1]].Position, pane.Vertices[pane.Indices[i + 2]].Position);
                var normal = Vector3.Cross(b - a, c - a);
                if (normal.LengthSquared() < 1e-12f)
                {
                    continue;
                }

                normal.Normalize();
                var along = MathF.Abs(normal.Y) > 0.9f ? Vector3.UnitX : Vector3.Normalize(Vector3.Cross(Vector3.Up, normal));
                foreach (var corner in Cut(a, b, c, 0.045f).Chunk(3))
                {
                    var middle = (corner[0] + corner[1] + corner[2]) / 3;
                    var color = GetGlass(new Vector2(MathF.Abs(Vector3.Dot(middle, along)), middle.Y) / GlassPiece, s_glass.Length);
                    pieces[color < 0 ? s_glass.Length : color].AddRange(corner.Select(place => new ModelVertex(place, normal, Color.White, Vector2.Zero)));
                }
            }
        }

        var parts = pieces.Select((piece, i) => new ModelPart(materials[i].Name, node, [.. piece], [.. Enumerable.Range(0, piece.Count)], materials[i], [], []));
        return new ModelScene("glass", nodes, [.. parts.Where(part => part.Indices.Length > 0)], [], []);
    }

    /// <summary>
    /// Cuts a triangle in two at its longest side, until no side is longer than the size.
    /// </summary>
    public static IEnumerable<Vector3> Cut(Vector3 a, Vector3 b, Vector3 c, float size)
    {
        // turns the corners, so that the longest side comes first
        for (var i = 0; i < 2 && (Vector3.Distance(a, b) < Vector3.Distance(b, c) || Vector3.Distance(a, b) < Vector3.Distance(c, a)); i++)
        {
            (a, b, c) = (b, c, a);
        }

        if (Vector3.Distance(a, b) <= size)
        {
            return [a, b, c];
        }

        var middle = (a + b) / 2;
        return Cut(a, middle, c, size).Concat(Cut(middle, b, c, size));
    }

    /// <summary>
    /// Gives the color of the piece of glass at a place, or -1 on the lead between two pieces.
    /// </summary>
    public static int GetGlass(Vector2 place, int colors)
    {
        var (first, second, color) = (float.MaxValue, float.MaxValue, 0);
        var (column, row) = ((int)MathF.Floor(place.X), (int)MathF.Floor(place.Y));
        for (var i = 0; i < 9; i++)
        {
            var (x, y) = (column + (i % 3) - 1, row + (i / 3) - 1);
            var chance = new Random(HashCell(x, y));
            var far = Vector2.Distance(place, new Vector2(x + 0.15f + (0.7f * chance.NextSingle()), y + 0.15f + (0.7f * chance.NextSingle())));
            if (far < first)
            {
                (first, second, color) = (far, first, chance.Next(colors));
            }
            else
            {
                second = MathF.Min(second, far);
            }
        }

        return second - first < 0.09f ? -1 : color;
    }

    private static int HashCell(int x, int y) => unchecked((x * 73856093) ^ (y * 19349663));

    private static void AddCandles(World world, ModelScene candle, Floor floor)
    {
        var chance = new Random(3);
        var flames = new List<Vector3>();
        foreach (var side in new[] { -1, 1 })
        {
            foreach (var x in new[] { -15.8f, -12.1f, -8.4f, -4.7f, 0 })
            {
                AddGroup(new Vector2(x, side * 2.95f), 0.42f, 16);
            }

            // leads up the steps, on both sides of the carpet
            for (var i = 0; i < 9; i++)
            {
                AddGroup(new Vector2(4.6f + (i * 1.25f), side * 2.6f), 0.2f, 5);
            }

            AddGroup(new Vector2(14, side * 1.7f), 0.5f, 26);
        }

        // stands at the end of the nave, below the windows of the apse
        AddGroup(new Vector2(16.6f, 0), 1.3f, 40);
        world.Lamps.AddRange(PalaceWorld.GatherLamps(flames).Select(lamp => lamp with
        {
            Color = new Vector3(0.042f, 0.019f, 0.0068f) * (lamp.Color.X / 0.0042f),
            Place = lamp.Place + new Vector3(0, 0.25f, 0)
        }));

        void AddGroup(Vector2 middle, float radius, int count)
        {
            for (var i = 0; i < count; i++)
            {
                var angle = i * 2.39996f;
                var far = radius * MathF.Sqrt((i + 0.5f) / count);
                var (x, z) = (middle.X + (MathF.Cos(angle) * far), middle.Y + (MathF.Sin(angle) * far));
                // makes the ones in the middle taller
                var size = 1.5f - (0.6f * far / radius) + (chance.NextSingle() * 0.35f);
                if (floor.GetHeight(x, z, FloorHeight + 5) is { } height)
                {
                    var flame = new Vector3(x, height - (candle.Bounds.Min.Y * size), z);
                    world.Props.Add(new Prop(candle, Matrix.CreateScale(size) * Matrix.CreateTranslation(flame)));
                    flames.Add(flame);
                }
            }
        }
    }

    /// <summary>
    /// Finds the highest surface below a height, for what has to stand on the steps.
    /// </summary>
    private sealed class Floor(ModelScene model)
    {
        private readonly List<(Vector3 A, Vector3 B, Vector3 C)> _triangles = [.. FindTriangles(model)];

        public float? GetHeight(float x, float z, float below)
        {
            float? best = null;
            foreach (var (a, b, c) in _triangles)
            {
                var area = ((b.X - a.X) * (c.Z - a.Z)) - ((c.X - a.X) * (b.Z - a.Z));
                var v = (((x - a.X) * (c.Z - a.Z)) - ((c.X - a.X) * (z - a.Z))) / area;
                var w = (((b.X - a.X) * (z - a.Z)) - ((x - a.X) * (b.Z - a.Z))) / area;
                var height = a.Y + (v * (b.Y - a.Y)) + (w * (c.Y - a.Y));
                if (v >= 0 && w >= 0 && v + w <= 1 && height < below && (best is null || height > best))
                {
                    best = height;
                }
            }

            return best;
        }

        private static IEnumerable<(Vector3 A, Vector3 B, Vector3 C)> FindTriangles(ModelScene model)
        {
            var nodes = model.ComputeMatrices([.. model.Nodes.Select(node => node.Rest)]);
            foreach (var part in model.Parts)
            {
                var places = part.Vertices.Select(vertex => Vector3.Transform(vertex.Position, nodes[part.Node])).ToArray();
                for (var i = 0; i < part.Indices.Length; i += 3)
                {
                    var (a, b, c) = (places[part.Indices[i]], places[part.Indices[i + 1]], places[part.Indices[i + 2]]);
                    // keeps what is flat enough to hold a candle
                    if (Vector3.Cross(b - a, c - a) is var normal && MathF.Abs(normal.Y) > 0.9f * normal.Length() && normal.Length() > 1e-7f)
                    {
                        yield return (a, b, c);
                    }
                }
            }
        }
    }
}
