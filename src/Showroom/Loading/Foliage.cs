using Microsoft.Xna.Framework;
using ModelViewer.Scene;

namespace Showroom.Loading;

/// <summary>
/// Makes the trees of a film light enough for a game. Such a tree has millions of triangles, and a scene has dozens of them.
/// </summary>
public static class Foliage
{
    // marks the parts that were made lighter
    private const string Name = "foliage";

    // stops the leaves from looking like the ones of another tree
    private const float LargestGrowth = 3;

    // are the most triangles for each kind of leaf, then for each kind of wood
    private const int MostLeaves = 90_000;
    private const int MostWood = 30_000;

    // keeps what is much larger than most pieces, such as the trunk among its twigs
    private const float LargePiece = 6;

    /// <summary>
    /// Tells if a part belongs to a tree that was made lighter, whose leaves need only a rough light.
    /// </summary>
    public static bool IsThin(ModelPart part) => part.Name == Name;

    /// <summary>
    /// Makes one part of a tree lighter. The leaves keep their shape, and the wood loses the detail of its bark.
    /// </summary>
    public static ModelPart Lighten(ModelPart part)
    {
        var most = part.Material.AlphaMode == AlphaMode.Cutout ? MostLeaves : MostWood;
        var thin = Thin(part, (int)MathF.Ceiling(part.Indices.Length / 3f / most));
        return (part.Material.AlphaMode == AlphaMode.Cutout ? thin : Join(thin, most)) with { Name = Name };
    }

    /// <summary>
    /// Joins the corners that are close to each other, such as the ones of a bark, until few enough triangles are left.
    /// </summary>
    public static ModelPart Join(ModelPart part, int most)
    {
        var places = part.Vertices.Select(vertex => vertex.Position).ToList();
        if (part.Indices.Length / 3 <= most || places.Count == 0)
        {
            return part;
        }

        var bounds = BoundingBox.CreateFromPoints(places);
        for (var cell = Vector3.Distance(bounds.Min, bounds.Max) / 1000; ; cell *= 1.4f)
        {
            var firsts = new Dictionary<(int, int, int), int>();
            var vertices = new List<ModelVertex>();
            var joined = new int[part.Vertices.Length];
            for (var i = 0; i < joined.Length; i++)
            {
                var place = (places[i] - bounds.Min) / cell;
                if (!firsts.TryGetValue(((int)place.X, (int)place.Y, (int)place.Z), out joined[i]))
                {
                    joined[i] = vertices.Count;
                    firsts[((int)place.X, (int)place.Y, (int)place.Z)] = joined[i];
                    vertices.Add(part.Vertices[i]);
                }
            }

            int[] indices = [.. part.Indices.Select(index => joined[index]).Chunk(3).Where(c => c[0] != c[1] && c[1] != c[2] && c[2] != c[0]).DistinctBy(c => (c.Min(), c.Max(), c.Sum())).SelectMany(c => c)];
            if (indices.Length / 3 <= most)
            {
                return part with { Vertices = [.. vertices], Indices = indices };
            }
        }
    }

    /// <summary>
    /// Keeps a part of the small pieces of a tree. The leaves that stay are larger, so that the tree hides as much of the sky.
    /// </summary>
    public static ModelPart Thin(ModelPart part, int every)
    {
        if (every <= 1 || part.Indices.Length == 0)
        {
            return part;
        }

        // finds the pieces from the corners that their triangles share
        int[] roots = [.. Enumerable.Range(0, part.Vertices.Length)];
        for (var i = 0; i + 2 < part.Indices.Length; i += 3)
        {
            var root = Find(part.Indices[i]);
            roots[Find(part.Indices[i + 1])] = root;
            roots[Find(part.Indices[i + 2])] = root;
        }

        var boxes = new Dictionary<int, BoundingBox>();
        for (var i = 0; i < part.Vertices.Length; i++)
        {
            var (root, place) = (Find(i), part.Vertices[i].Position);
            boxes[root] = boxes.TryGetValue(root, out var box) ? new BoundingBox(Vector3.Min(box.Min, place), Vector3.Max(box.Max, place)) : new BoundingBox(place, place);
        }

        var middle = boxes.Values.Select(GetSize).Order().ElementAt(boxes.Count / 2);
        var growth = part.Material.AlphaMode == AlphaMode.Cutout ? MathF.Min(MathF.Sqrt(every), LargestGrowth) : 1;
        var centers = new Dictionary<int, (Vector3 Center, float Growth)>();
        foreach (var ((root, box), i) in boxes.Select((item, i) => (item, i)))
        {
            var isLarge = GetSize(box) > middle * LargePiece;
            if (isLarge || i % every == 0)
            {
                centers[root] = ((box.Min + box.Max) / 2, isLarge ? 1 : growth);
            }
        }

        var places = new Dictionary<int, int>();
        var vertices = new List<ModelVertex>();
        var indices = new List<int>();
        for (var i = 0; i + 2 < part.Indices.Length; i += 3)
        {
            if (!centers.TryGetValue(Find(part.Indices[i]), out var piece))
            {
                continue;
            }

            foreach (var index in part.Indices.AsSpan(i, 3))
            {
                if (!places.TryGetValue(index, out var place))
                {
                    place = vertices.Count;
                    places[index] = place;
                    var vertex = part.Vertices[index];
                    vertices.Add(vertex with { Position = piece.Center + ((vertex.Position - piece.Center) * piece.Growth) });
                }

                indices.Add(place);
            }
        }

        return part with { Vertices = [.. vertices], Indices = [.. indices] };

        int Find(int vertex)
        {
            while (roots[vertex] != vertex)
            {
                roots[vertex] = roots[roots[vertex]];
                vertex = roots[vertex];
            }

            return vertex;
        }

        static float GetSize(BoundingBox box) => Vector3.Distance(box.Min, box.Max);
    }
}
