using Microsoft.Xna.Framework;
using ModelViewer.Loading;
using ModelViewer.Scene;

namespace Showroom.Worlds;

/// <summary>
/// Shows a traveler in a field of red grass, between forests in their autumn colors.
/// </summary>
public static class AutumnWorld
{
    private const int NearBlades = 420000;

    private const int FarBlades = 160000;

    // are the colors that the author gives to the grass, from its shade to its light
    private static readonly Vector3[] s_grass = [new(0.42f, 0.09f, 0.005f), new(0.776f, 0.215f, 0.01f), new(0.95f, 0.1f, 0.005f), new(0.8f, 0.05f, 0.005f), new(1, 0.24f, 0.01f), new(0.95f, 0.28f, 0.02f)];

    private static readonly Vector3[] s_leaves = [new(0.75f, 0.05f, 0.008f), new(0.9f, 0.23f, 0.01f), new(0.75f, 0.05f, 0.008f), new(0.55f, 0.13f, 0.01f), new(0.9f, 0.23f, 0.01f), new(0.75f, 0.05f, 0.008f), new(0.3f, 0.36f, 0.02f)];

    public static World Load(string root)
    {
        var world = new World();
        var materials = new SharedMaterials(world);
        var model = ModelImporter.Load(Path.Combine(root, "scene.gltf"));
        var parts = model.Parts.Where(part => part.Material.Name is not ("atmoFog" or "atmoFog2")).ToArray();
        world.Props.Add(new Prop(Shapes.Dress(new ModelScene(model.Name, model.Nodes, parts, [], model.Warnings), Tune), Matrix.Identity));
        GrowGrass();
        world.WalkSpeed = 6;
        world.Mood = new Mood
        {
            Sun = Vector3.Normalize(new Vector3(-0.618f, 0.485f, 0.618f)),
            SunColor = new Vector3(2.1f, 1.7f, 1.4f),
            Zenith = new Vector3(0.03f, 0.1f, 0.2f),
            Horizon = new Vector3(0.24f, 0.24f, 0.36f),
            Ground = new Vector3(0.4f, 0.14f, 0.05f),
            Fog = new Vector3(0.24f, 0.14f, 0.17f),
            FogDensity = 0.0006f,
            FogHeight = 0.004f,
            Ambient = 0.42f,
            Glow = 0.08f,
            Beams = 0.2f,
            Saturation = 1.15f,
            ShadowRange = 160
        };
        return world;

        ModelMaterial Tune(ModelPart part)
        {
            var material = part.Material;
            return material.Name switch
            {
                // gives each tree a color of its own, as the author does with a random number for each object
                "canopy" => Paint(s_leaves[part.Node * 3 % s_leaves.Length]),
                "tree" => Paint(new Vector3(0.4f, 0.34f, 0.25f)),
                "ground" or "ground2" => Paint(new Vector3(0.7f, 0.16f, 0.01f)),
                "Cloud" => materials.Get(material with { Color = new Vector3(0.78f, 0.76f, 0.86f), Emissive = new Vector3(0.05f, 0.04f, 0.09f), Roughness = 1 }, new Look { HasShadow = false }),
                "flower" or "flowerParticles" => materials.Get(material with { Color = new Vector3(0.95f, 0.8f, 0.95f), Emissive = new Vector3(0.08f, 0.06f, 0.11f), Roughness = 0.9f }, new Look { Wind = 0.05f }),
                "skin" => Paint(new Vector3(0.8f, 0.36f, 0.24f)),
                "hair" => Paint(new Vector3(0.06f, 0.016f, 0.02f)),
                "shirt" => Paint(new Vector3(0.24f, 0.026f, 0.03f)),
                "pants" => Paint(new Vector3(0.08f, 0.08f, 0.22f)),
                "straps" => Paint(new Vector3(0.2f, 0.022f, 0.035f)),
                "backpack" => Paint(new Vector3(0.055f, 0.14f, 0.2f)),
                "watch1" or "watch2" => Paint(new Vector3(0.6f, 0.45f, 0.6f)),
                _ => Paint(material.Color)
            };

            // takes out the white light that the conversion gives to a material which looks like a drawing
            ModelMaterial Paint(Vector3 color) => materials.Get(material with { Color = color, Metallic = 0, Roughness = 1, Emissive = color * 0.06f, EmissiveMap = null }, Look.Default);
        }

        // grows the grass again on the ground of the author, because glTF has no hairs
        void GrowGrass()
        {
            var places = model.ComputeMatrices([.. model.Nodes.Select(node => node.Rest)]);
            var random = new Random(5);
            var grass = materials.Get(new ModelMaterial("grass") { Roughness = 1, Emissive = new Vector3(0.1f, 0.016f, 0.001f) }, new Look { Wind = 0.12f, HasShadow = false });
            foreach (var part in parts.Where(part => part.Material.Name is "ground" or "ground2"))
            {
                var isNear = part.Material.Name == "ground";
                var ground = part.Indices.Chunk(3).Select(corners => corners.Select(corner => Vector3.Transform(part.Vertices[corner].Position, places[part.Node])).ToArray()).ToArray();
                var areas = ground.Select(corners => Vector3.Cross(corners[1] - corners[0], corners[2] - corners[0]).Length()).ToArray();
                var step = areas.Sum() / (isNear ? NearBlades : FarBlades);
                var left = 0f;
                var vertices = new List<ModelVertex>();
                var indices = new List<int>();
                for (var i = 0; i < ground.Length; i++)
                {
                    var (a, b, c) = (ground[i][0], ground[i][1], ground[i][2]);
                    var normal = Vector3.Normalize(Vector3.Cross(b - a, c - a));
                    normal *= MathF.Sign(normal.Y);
                    for (left += areas[i]; left > step; left -= step)
                    {
                        var (u, v) = (random.NextSingle(), random.NextSingle());
                        (u, v) = u + v > 1 ? (1 - u, 1 - v) : (u, v);
                        AddBlade(vertices, indices, a + ((b - a) * u) + ((c - a) * v), normal, isNear ? 1 : 3.2f);
                    }
                }

                world.Props.Add(new Prop(Shapes.Single("grass", [.. vertices], [.. indices], grass), Matrix.Identity));
            }

            void AddBlade(List<ModelVertex> vertices, List<int> indices, Vector3 place, Vector3 normal, float size)
            {
                var turn = random.NextSingle() * MathHelper.TwoPi;
                var side = new Vector3(MathF.Cos(turn), 0, MathF.Sin(turn)) * (0.022f * size);
                var height = size * (0.35f + (random.NextSingle() * 0.4f));
                var lean = new Vector3(random.NextSingle() - 0.3f, 0, random.NextSingle() - 0.5f) * (height * 0.7f);
                // changes the color slowly from place to place, and a little from blade to blade
                var shade = (Shapes.Noise(place.X * 0.07f, place.Z * 0.07f) * 0.75f) + (random.NextSingle() * 0.25f);
                var at = shade * (s_grass.Length - 1);
                var index = Math.Min((int)at, s_grass.Length - 2);
                var color = Vector3.Lerp(s_grass[index], s_grass[index + 1], at - index);
                var first = vertices.Count;
                var middle = place + (Vector3.Up * height * 0.6f) + (lean * 0.35f);
                vertices.Add(new ModelVertex(place - side, normal, new Color(color * 0.5f), Vector2.UnitY));
                vertices.Add(new ModelVertex(place + side, normal, new Color(color * 0.5f), Vector2.One));
                vertices.Add(new ModelVertex(middle - (side * 0.7f), normal, new Color(color * 0.85f), new Vector2(0, 0.4f)));
                vertices.Add(new ModelVertex(middle + (side * 0.7f), normal, new Color(color * 0.85f), new Vector2(1, 0.4f)));
                vertices.Add(new ModelVertex(place + (Vector3.Up * height) + lean, normal, new Color(color), new Vector2(0.5f, 0)));
                indices.AddRange([first, first + 1, first + 2, first + 1, first + 3, first + 2, first + 2, first + 3, first + 4]);
            }
        }
    }
}
