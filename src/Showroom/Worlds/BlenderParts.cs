using Microsoft.Xna.Framework;
using ModelViewer.Drawing;
using ModelViewer.Scene;

namespace Showroom.Worlds;

/// <summary>
/// Gives back to the scenes of Blender what the conversion to glTF loses, because only Blender can compute it.
/// </summary>
public static class BlenderParts
{
    /// <summary>
    /// Lays an image on a part from the side that each triangle faces, for a surface that has no coordinates. The size is the one of the image, in the units of the part.
    /// </summary>
    public static ModelPart Wrap(ModelPart part, float size)
    {
        var vertices = new List<ModelVertex>();
        var places = new Dictionary<(int Index, int Side), int>();
        var indices = new int[part.Indices.Length];
        for (var i = 0; i < indices.Length; i += 3)
        {
            var (a, b, c) = (part.Vertices[part.Indices[i]].Position, part.Vertices[part.Indices[i + 1]].Position, part.Vertices[part.Indices[i + 2]].Position);
            var normal = Vector3.Cross(b - a, c - a);
            var (x, y, z) = (MathF.Abs(normal.X), MathF.Abs(normal.Y), MathF.Abs(normal.Z));
            var side = y >= x && y >= z ? 1 : x >= z ? 0 : 2;
            for (var corner = i; corner < i + 3; corner++)
            {
                var key = (part.Indices[corner], side);
                if (!places.TryGetValue(key, out var place))
                {
                    place = vertices.Count;
                    places[key] = place;
                    var vertex = part.Vertices[key.Item1];
                    var at = vertex.Position / size;
                    vertices.Add(vertex with { TextureCoordinate = side == 1 ? new Vector2(at.X, at.Z) : side == 0 ? new Vector2(at.Z, -at.Y) : new Vector2(at.X, -at.Y) });
                }

                indices[corner] = place;
            }
        }

        return part with { Vertices = [.. vertices], Indices = indices };
    }

    /// <summary>
    /// Cuts a part where its second coordinates go from one image to the next, for a model that is painted on several images side by side.
    /// </summary>
    public static IEnumerable<ModelPart> SplitTiles(ModelPart part, Func<int, ModelMaterial> getMaterial)
    {
        var tiles = part.Indices.Chunk(3).ToLookup(corners => (int)MathF.Floor(corners.Average(corner => part.Vertices[corner].SecondCoordinate.X)));
        foreach (var tile in tiles.OrderBy(tile => tile.Key))
        {
            var places = new Dictionary<int, int>();
            var vertices = new List<ModelVertex>();
            var indices = new List<int>();
            foreach (var corner in tile.SelectMany(corners => corners))
            {
                if (!places.TryGetValue(corner, out var place))
                {
                    place = vertices.Count;
                    places[corner] = place;
                    var vertex = part.Vertices[corner];
                    vertices.Add(vertex with { TextureCoordinate = vertex.SecondCoordinate - new Vector2(tile.Key, 0) });
                }

                indices.Add(place);
            }

            yield return part with { Vertices = [.. vertices], Indices = [.. indices], Material = getMaterial(tile.Key) };
        }
    }

    /// <summary>
    /// Makes the image of the directions of a surface from the one of its heights, where white is high.
    /// </summary>
    public static ModelImage Raise(ModelImage heights, float strength)
    {
        var decoded = TextureLoader.Decode(heights);
        var (width, height) = (decoded.Width, decoded.Height);
        var pixels = new Color[width * height];
        Parallel.For(0, height, y =>
        {
            for (var x = 0; x < width; x++)
            {
                var normal = Vector3.Normalize(new Vector3((Get(x - 1, y) - Get(x + 1, y)) * strength, (Get(x, y + 1) - Get(x, y - 1)) * strength, 1));
                pixels[(y * width) + x] = new Color((normal * 0.5f) + new Vector3(0.5f));
            }
        });
        return new ModelImage($"{heights.Name} raised", [], pixels, width, height);

        // goes on at the other end, because the image is repeated
        float Get(int x, int y) => decoded.Pixels[((((y + height) % height) * width) + ((x + width) % width)) * 4] / 255f;
    }
}
