using Microsoft.Xna.Framework;
using ModelViewer.Scene;

namespace Showroom.Worlds;

/// <summary>
/// Makes the few shapes that no game gives, such as the ground under its buildings.
/// </summary>
public static class Shapes
{
    /// <summary>
    /// Makes a ground from a height for each place. Its image is repeated with the given size.
    /// </summary>
    public static ModelScene Ground(string name, Vector2 center, float size, int steps, float imageSize, Func<float, float, float> getHeight, Func<float, float, Color> getColor, ModelMaterial material)
    {
        var vertices = new ModelVertex[(steps + 1) * (steps + 1)];
        var step = size / steps;
        for (var i = 0; i < vertices.Length; i++)
        {
            var x = center.X - (size / 2) + (i % (steps + 1) * step);
            var z = center.Y - (size / 2) + (i / (steps + 1) * step);
            var normal = new Vector3(getHeight(x - 0.5f, z) - getHeight(x + 0.5f, z), 1, getHeight(x, z - 0.5f) - getHeight(x, z + 0.5f));
            vertices[i] = new ModelVertex(
                new Vector3(x, getHeight(x, z), z), Vector3.Normalize(normal), getColor(x, z), new Vector2(x, z) / imageSize);
        }

        var indices = new List<int>();
        for (var z = 0; z < steps; z++)
        {
            for (var x = 0; x < steps; x++)
            {
                var i = x + (z * (steps + 1));
                indices.AddRange([i, i + 1, i + steps + 1, i + 1, i + steps + 2, i + steps + 1]);
            }
        }

        return Single(name, vertices, [.. indices], material);
    }

    public static ModelScene Sphere(string name, float radius, int steps, Func<Vector3, Color> getColor, ModelMaterial material)
    {
        var vertices = new List<ModelVertex>();
        var indices = new List<int>();
        for (var y = 0; y <= steps; y++)
        {
            for (var x = 0; x <= steps * 2; x++)
            {
                var (up, around) = (MathF.PI * y / steps, MathF.PI * x / steps);
                var direction = new Vector3(MathF.Sin(up) * MathF.Cos(around), MathF.Cos(up), MathF.Sin(up) * MathF.Sin(around));
                vertices.Add(new ModelVertex(direction * radius, direction, getColor(direction), new Vector2(x / (steps * 2f), y / (float)steps)));
                if (y < steps && x < steps * 2)
                {
                    var i = x + (y * ((steps * 2) + 1));
                    var below = i + (steps * 2) + 1;
                    indices.AddRange([i, i + 1, below, i + 1, below + 1, below]);
                }
            }
        }

        return Single(name, [.. vertices], [.. indices], material);
    }

    public static ModelScene Single(string name, ModelVertex[] vertices, int[] indices, ModelMaterial material)
    {
        return new ModelScene(name, [new ModelNode(name, -1, Matrix.Identity)], [new ModelPart(name, 0, vertices, indices, material, [], [])], [], []);
    }

    /// <summary>
    /// Gives a smooth number from 0 to 1 for each place, which is always the same.
    /// </summary>
    public static float Noise(float x, float z)
    {
        var (left, near) = (MathF.Floor(x), MathF.Floor(z));
        var (u, v) = (x - left, z - near);
        (u, v) = (u * u * (3 - (2 * u)), v * v * (3 - (2 * v)));
        return MathHelper.Lerp(
            MathHelper.Lerp(Hash(left, near), Hash(left + 1, near), u), MathHelper.Lerp(Hash(left, near + 1), Hash(left + 1, near + 1), u), v);

        static float Hash(float a, float b)
        {
            var h = unchecked(((int)a * 374761393) + ((int)b * 668265263));
            h = unchecked((h ^ (h >> 13)) * 1274126177);
            return ((h ^ (h >> 16)) & 0xffff) / 65535f;
        }
    }

    /// <summary>
    /// Changes the materials of a model, and keeps its shape.
    /// </summary>
    public static ModelScene Dress(ModelScene model, Func<ModelPart, ModelMaterial> getMaterial)
    {
        return new ModelScene(model.Name, model.Nodes, [.. model.Parts.Select(part => part with { Material = getMaterial(part) })], model.Clips, model.Warnings) { Lamps = model.Lamps };
    }

    /// <summary>
    /// Leaves out the shapes that only stop the player. Godot knows them by the end of their name, and never draws them.
    /// </summary>
    public static ModelScene RemoveColliders(ModelScene model)
    {
        return new ModelScene(model.Name, model.Nodes, [.. model.Parts.Where(part => !model.Nodes[part.Node].Name.Contains("colonly", StringComparison.OrdinalIgnoreCase))], model.Clips, model.Warnings) { Lamps = model.Lamps };
    }
}
