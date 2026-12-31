using Microsoft.Xna.Framework;
using ModelViewer.Loading;
using ModelViewer.Scene;

namespace Showroom.Worlds;

/// <summary>
/// Shows a child on a bed, which a big pink monster carries on its head.
/// </summary>
public static class MonsterWorld
{
    public static World Load(string root)
    {
        var world = new World();
        var materials = new SharedMaterials(world);
        var model = ModelImporter.Load(Path.Combine(root, "scene.gltf"));
        var places = model.ComputeMatrices([.. model.Nodes.Select(node => node.Rest)]);
        var parts = model.Parts.Where(part => part.Material.Name != "light softboxes").Select(Dress).ToArray();
        world.Props.Add(new Prop(new ModelScene(model.Name, model.Nodes, parts, [], model.Warnings), Matrix.Identity));
        world.Lamps.Add(new Lamp(new Vector3(-3.2f, 4.2f, 4), new Vector3(2.6f, 1.9f, 1.25f), 12));
        world.Lamps.Add(new Lamp(new Vector3(3.6f, 3.2f, 3), new Vector3(1.3f, 0.85f, 0.5f), 11));
        world.Lamps.Add(new Lamp(new Vector3(2.6f, 1.4f, -1.4f), new Vector3(1.8f, 0.7f, 0.6f), 6));
        world.Lamps.Add(new Lamp(new Vector3(-2.6f, 1.2f, -1.4f), new Vector3(1, 0.6f, 1.5f), 6));
        world.WalkSpeed = 2;
        world.Mood = new Mood
        {
            Sun = Vector3.Normalize(new Vector3(-0.5f, 0.7f, 0.6f)),
            SunColor = new Vector3(0.3f, 0.21f, 0.14f),
            Zenith = new Vector3(0.03f, 0.02f, 0.012f),
            Horizon = new Vector3(0.045f, 0.028f, 0.013f),
            Ground = new Vector3(0.03f, 0.018f, 0.008f),
            Fog = new Vector3(0.1f, 0.06f, 0.03f),
            FogDensity = 0,
            Ambient = 2.6f,
            Glow = 0.05f,
            ShadowRange = 14,
            ShadeRadius = 0.4f
        };
        return world;

        ModelPart Dress(ModelPart part)
        {
            var material = part.Material;
            return material.Name switch
            {
                "monster" => PaintMonster(part) with { Material = materials.Get(material with { Color = Vector3.One, Metallic = 0, Roughness = 0.32f, Coat = 0.5f, CoatRoughness = 0.15f }, Look.Default) },
                "wall" => part with { Material = Paint(new Vector3(0.42f, 0.25f, 0.09f), 0.8f) },
                "Fabric pyjamas" => part with { Material = Paint(new Vector3(0.14f, 0.085f, 0.3f), 0.9f) },
                "Fabric sheet" => part with { Material = Paint(new Vector3(0.09f, 0.09f, 0.11f), 0.9f) },
                "Fabric mattress" => part with { Material = Paint(new Vector3(0.3f, 0.29f, 0.34f), 0.9f) },
                "Fabric bandages" => part with { Material = Paint(new Vector3(0.5f), 0.9f) },
                "hands" => part with { Material = Paint(new Vector3(0.6f, 0.3f, 0.19f), 0.5f) },
                "Fur 01" => part with { Material = Paint(new Vector3(0.12f, 0.055f, 0.02f), 0.7f) },
                "Metal scratched" => part with { Material = materials.Get(material with { Color = new Vector3(0.6f), Metallic = 1, Roughness = 0.35f }, Look.Default) },
                "white gloss high" => part with { Material = Paint(new Vector3(0.8f, 0.76f, 0.68f), 0.12f) },
                "red dark gloss high" => part with { Material = Paint(new Vector3(0.012f, 0.008f, 0.008f), 0.08f) },
                var name when name.StartsWith("Wood", StringComparison.Ordinal) => part with { Material = Paint(new Vector3(0.5f, 0.25f, 0.055f), 0.45f) },
                _ => part with { Material = materials.Get(material, Look.Default) }
            };

            ModelMaterial Paint(Vector3 color, float roughness) => materials.Get(material with { Color = color, Metallic = 0, Roughness = roughness }, Look.Default);
        }

        // goes from violet in the middle to pink at the ends, as the light that crosses the skin does in the picture of the author
        ModelPart PaintMonster(ModelPart part)
        {
            var (violet, pink) = (new Vector3(0.5f, 0.25f, 0.46f), new Vector3(0.85f, 0.24f, 0.27f));
            return part with
            {
                Vertices = [.. part.Vertices.Select(vertex =>
                {
                    var place = Vector3.Transform(vertex.Position, places[part.Node]);
                    var middle = new Vector2(place.X, (place.Y - 0.7f) * 1.3f).Length();
                    return vertex with { Color = new Color(Vector3.Lerp(violet, pink, MathHelper.SmoothStep(0, 1, (middle - 0.5f) / 1.2f))) };
                })]
            };
        }
    }
}
