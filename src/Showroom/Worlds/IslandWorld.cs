using Microsoft.Xna.Framework;
using ModelViewer.Loading;
using ModelViewer.Scene;

namespace Showroom.Worlds;

/// <summary>
/// Shows a city of stone that covers its islands, with castles, bridges and boats.
/// </summary>
public static class IslandWorld
{
    private const float SeaLevel = 99.5f;

    private const int Trees = 9000;

    // is the size of a square of the map that knows how high its buildings are
    private const float Square = 3;

    public static World Load(string root)
    {
        var world = new World();
        var materials = new SharedMaterials(world);
        var model = ModelImporter.Load(Path.Combine(root, "scene.gltf"));

        // leaves out the two planes that made the clouds and the haze for the camera of the author, and the trees that wait far away to be copied
        var parts = model.Parts.Where(part => part.Material.Name is not ("Material.017" or "Material.020") && !IsTree(part)).ToArray();
        world.Props.Add(new Prop(Shapes.Dress(new ModelScene(model.Name, model.Nodes, parts, [], model.Warnings), part => Tune(part.Material)), Matrix.Identity));
        PlantTrees();
        world.WalkSpeed = 40;
        world.Mood = new Mood
        {
            Sun = Vector3.Normalize(new Vector3(-0.75f, 0.3f, 0.3f)),
            SunColor = new Vector3(5.6f, 3.6f, 1.9f),
            Zenith = new Vector3(0.1f, 0.18f, 0.36f),
            Horizon = new Vector3(0.62f, 0.5f, 0.42f),
            Ground = new Vector3(0.2f, 0.22f, 0.2f),
            Fog = new Vector3(0.42f, 0.36f, 0.34f),
            FogDensity = 0.00022f,
            FogHeight = 0.004f,
            Ambient = 0.55f,
            Clouds = 0.4f,
            Beams = 0.15f,
            ShadowRange = 900,
            ShadeRadius = 3
        };
        return world;

        bool IsTree(ModelPart part) => model.Nodes[part.Node].Name.StartsWith("tree_Lp", StringComparison.Ordinal);

        void PlantTrees()
        {
            var places = model.ComputeMatrices([.. model.Nodes.Select(node => node.Rest)]);
            // takes the three light trees of the author, and lets each one stand at the center of its own small scene
            var trees = model.Parts.Where(part => model.Nodes[part.Node].Name is "tree_Lp.001" or "tree_Lp.002" or "tree_Lp.003").GroupBy(part => part.Node)
                .Select(tree => Shapes.Dress(new ModelScene(model.Nodes[tree.Key].Name, [new ModelNode("tree", -1, Matrix.Identity)], [.. tree.Select(part => part with { Node = 0 })], [], []),
                    part => Tune(part.Material))).ToArray();
            var isIsland = parts.ToLookup(part => part.Material.Name is "Material.052" or "Material.055");
            var roofs = new Dictionary<(int, int), float>();
            foreach (var part in isIsland[false])
            {
                foreach (var place in part.Vertices.Select(vertex => Vector3.Transform(vertex.Position, places[part.Node])))
                {
                    var square = GetSquare(place);
                    roofs[square] = MathF.Max(place.Y, roofs.GetValueOrDefault(square));
                }
            }

            var grounds = new List<(Vector3 Place, float Area)>();
            foreach (var part in isIsland[true])
            {
                foreach (var corners in part.Indices.Chunk(3))
                {
                    var (a, b, c) = (GetPlace(corners[0]), GetPlace(corners[1]), GetPlace(corners[2]));
                    var cross = Vector3.Cross(b - a, c - a);
                    var center = (a + b + c) / 3;
                    // keeps the cliffs bare, and the buildings free
                    if (center.Y > SeaLevel + 1.5f && MathF.Abs(cross.Y) > cross.Length() * 0.35f && roofs.GetValueOrDefault(GetSquare(center)) < center.Y - 0.5f)
                    {
                        grounds.Add((center, cross.Length()));
                    }
                }

                Vector3 GetPlace(int corner) => Vector3.Transform(part.Vertices[corner].Position, places[part.Node]);
            }

            var random = new Random(7);
            var step = grounds.Sum(ground => ground.Area) / Trees;
            var left = 0f;
            foreach (var (place, area) in grounds)
            {
                for (left += area; left > step; left -= step)
                {
                    var spread = MathF.Sqrt(area) * 0.4f;
                    var move = new Vector3((random.NextSingle() - 0.5f) * spread, -0.2f, (random.NextSingle() - 0.5f) * spread);
                    var size = 0.36f + (random.NextSingle() * 0.34f);
                    world.Props.Add(new Prop(trees[random.Next(trees.Length)], Matrix.CreateScale(size) * Matrix.CreateRotationY(random.NextSingle() * MathHelper.TwoPi) * Matrix.CreateTranslation(place + move)));
                }
            }

            (int, int) GetSquare(Vector3 place) => ((int)MathF.Floor(place.X / Square), (int)MathF.Floor(place.Z / Square));
        }

        ModelMaterial Tune(ModelMaterial material)
        {
            return material.Name switch
            {
                "water" or "water.001" or "water.002" => materials.Get(material with { Color = new Vector3(0.006f, 0.04f, 0.055f), Transmission = 0, Opacity = 0.88f, Roughness = 0.08f, AlphaMode = AlphaMode.Blend },
                    new Look { IsWater = true, HasShadow = false }),
                "branch_1" or "branch_1.001" or "branch_1.002" or "branch_1.003" => materials.Get(material with { Color = new Vector3(0.5f, 0.52f, 0.4f), AlphaMode = AlphaMode.Cutout, AlphaCutoff = 0.4f, Roughness = 0.9f }, new Look { Wind = 0.1f }),
                // keeps the sand under the water, because the edges of its squares show when it comes out
                "Material.008" or "Material.014" or "Material.015" or "underwater" => materials.Get(material with { Color = new Vector3(0.3f, 0.36f, 0.3f), AlphaMode = AlphaMode.Opaque, Roughness = 0.95f }, Look.Default),
                "Material.052" or "Material.055" => materials.Get(material with { Color = new Vector3(0.3f, 0.36f, 0.22f), Roughness = 0.95f }, Look.Default),
                "birds1.001" or "birds2" => materials.Get(material with { AlphaMode = AlphaMode.Cutout }, new Look { HasShadow = false }),
                // gives back the slates, the red walls and the wood of the boats, which the author computes from a pattern
                "Material.037" or "Material.049" or "Material.057" or "Material.092" => materials.Get(material with { Color = new Vector3(0.12f, 0.085f, 0.13f), Roughness = 0.5f }, Look.Default),
                "Material.027" => materials.Get(material with { Color = new Vector3(0.24f, 0.03f, 0.025f), Roughness = 0.8f }, Look.Default),
                "Material.069" or "Material.082" or "Material.094" or "Material.098" => materials.Get(material with { Color = new Vector3(0.1f, 0.036f, 0.024f), Roughness = 0.7f }, Look.Default),
                "Material.045" or "Material.059" or "Material.088" => materials.Get(material with { Color = new Vector3(0.3f, 0.26f, 0.24f) * (material.BaseMap is null ? 0.5f : 1), Roughness = 0.85f }, Look.Default),
                var name when name.StartsWith("castle", StringComparison.Ordinal) => materials.Get(material with { Color = new Vector3(0.52f, 0.47f, 0.42f), Roughness = 0.9f }, Look.Default),
                _ => materials.Get(material with { Color = material.Color * 0.6f, Roughness = MathF.Max(material.Roughness, 0.6f) }, Look.Default)
            };
        }
    }
}
