using System.Numerics;

namespace Showroom.Lighting;

/// <summary>
/// What a ray meets first: the triangle, how far it is, where in it, and if its corners turn counterclockwise from there.
/// </summary>
public readonly record struct RayHit(int Triangle, float Distance, float U, float V, bool IsFront)
{
    public bool IsThere => Triangle >= 0;
}

/// <summary>
/// Sorts triangles in boxes inside of boxes, so that a ray only tests the few that are on its way.
/// </summary>
public sealed class RayTree
{
    private const int LargestLeaf = 4;
    private const int Bins = 12;

    // is enough for a tree of billions of triangles
    private const int Deepest = 96;

    private readonly Node[] _nodes;
    private readonly int[] _order;
    private readonly (Vector3 Corner, Vector3 One, Vector3 Two)[] _triangles;
    private int _count = 1;

    /// <param name="corners">The three corners of each triangle.</param>
    public RayTree(Vector3[] corners)
    {
        var count = corners.Length / 3;
        _order = [.. Enumerable.Range(0, count)];
        _nodes = new Node[Math.Max(1, count * 2)];
        var boxes = new (Vector3 Min, Vector3 Max)[count];
        Parallel.For(0, count, i =>
        {
            var (a, b, c) = (corners[i * 3], corners[(i * 3) + 1], corners[(i * 3) + 2]);
            boxes[i] = (Vector3.Min(a, Vector3.Min(b, c)), Vector3.Max(a, Vector3.Max(b, c)));
        });
        if (count > 0)
        {
            Build(0, 0, count, 0, boxes);
        }

        // puts the triangles in the order of the tree, so that the ones that are read together are side by side in memory
        _triangles = [.. _order.Select(i => (corners[i * 3], corners[(i * 3) + 1] - corners[i * 3], corners[(i * 3) + 2] - corners[i * 3]))];
    }

    // holds the place of its first child, or of its first triangle when it has some
    private record struct Node(Vector3 Min, int First, Vector3 Max, int Count);

    /// <summary>
    /// Finds the first triangle on the way. The test refuses the ones that have a hole there.
    /// </summary>
    public RayHit Find(Vector3 from, Vector3 direction, float farthest, Func<int, float, float, bool>? isSolid = null, bool isAnyEnough = false)
    {
        var best = new RayHit(-1, farthest, 0, 0, false);
        if (_triangles.Length == 0)
        {
            return best;
        }

        var inverse = Vector3.One / new Vector3(Avoid(direction.X), Avoid(direction.Y), Avoid(direction.Z));
        Span<int> stack = stackalloc int[Deepest];
        var (depth, node) = (0, 0);
        while (true)
        {
            ref readonly var here = ref _nodes[node];
            if (here.Count > 0)
            {
                for (var i = here.First; i < here.First + here.Count; i++)
                {
                    ref readonly var triangle = ref _triangles[i];
                    var p = Vector3.Cross(direction, triangle.Two);
                    var det = Vector3.Dot(triangle.One, p);
                    if (det == 0)
                    {
                        continue;
                    }

                    var scale = 1 / det;
                    var to = from - triangle.Corner;
                    var u = Vector3.Dot(to, p) * scale;
                    if (u is < 0 or > 1)
                    {
                        continue;
                    }

                    var q = Vector3.Cross(to, triangle.One);
                    var v = Vector3.Dot(direction, q) * scale;
                    var distance = Vector3.Dot(triangle.Two, q) * scale;
                    if (v < 0 || u + v > 1 || distance <= 0 || distance >= best.Distance || (isSolid is not null && !isSolid(_order[i], u, v)))
                    {
                        continue;
                    }

                    best = new RayHit(_order[i], distance, u, v, det > 0);
                    if (isAnyEnough)
                    {
                        return best;
                    }
                }
            }
            else
            {
                var (left, right) = (Enter(here.First, best.Distance), Enter(here.First + 1, best.Distance));
                if (left < float.MaxValue || right < float.MaxValue)
                {
                    // goes to the closest box first, because what it finds there often hides the other
                    node = left <= right ? here.First : here.First + 1;
                    if (MathF.Max(left, right) < float.MaxValue)
                    {
                        stack[depth++] = left <= right ? here.First + 1 : here.First;
                    }

                    continue;
                }
            }

            if (depth == 0)
            {
                return best;
            }

            node = stack[--depth];
        }

        float Enter(int index, float limit)
        {
            ref readonly var box = ref _nodes[index];
            var (one, two) = ((box.Min - from) * inverse, (box.Max - from) * inverse);
            var (near, far) = (Vector3.Min(one, two), Vector3.Max(one, two));
            var enter = MathF.Max(0, MathF.Max(near.X, MathF.Max(near.Y, near.Z)));
            var leave = MathF.Min(limit, MathF.Min(far.X, MathF.Min(far.Y, far.Z)));
            return enter <= leave ? enter : float.MaxValue;
        }
    }

    // keeps a direction away from zero, which has no inverse
    private static float Avoid(float value) => MathF.Abs(value) < 1e-12f ? 1e-12f : value;

    private static float Get(Vector3 value, int axis) => axis == 0 ? value.X : axis == 1 ? value.Y : value.Z;

    private static float Measure(Vector3 min, Vector3 max)
    {
        var size = max - min;
        return (size.X * size.Y) + (size.Y * size.Z) + (size.Z * size.X);
    }

    private void Build(int node, int first, int count, int depth, (Vector3 Min, Vector3 Max)[] boxes)
    {
        var (min, max) = (new Vector3(float.MaxValue), new Vector3(float.MinValue));
        var (low, high) = (min, max);
        for (var i = first; i < first + count; i++)
        {
            var box = boxes[_order[i]];
            (min, max) = (Vector3.Min(min, box.Min), Vector3.Max(max, box.Max));
            var center = (box.Min + box.Max) / 2;
            (low, high) = (Vector3.Min(low, center), Vector3.Max(high, center));
        }

        var size = high - low;
        var axis = size.X > size.Y && size.X > size.Z ? 0 : size.Y > size.Z ? 1 : 2;
        if (count <= LargestLeaf || depth >= Deepest - 2 || Get(size, axis) <= 0)
        {
            _nodes[node] = new Node(min, first, max, count);
            return;
        }

        // tries a few places for the cut, and keeps the one where a ray has the least to test
        var (start, scale) = (Get(low, axis), Bins / Get(size, axis));
        Span<int> counts = stackalloc int[Bins];
        Span<Vector3> mins = stackalloc Vector3[Bins];
        Span<Vector3> maxs = stackalloc Vector3[Bins];
        mins.Fill(new Vector3(float.MaxValue));
        maxs.Fill(new Vector3(float.MinValue));
        for (var i = first; i < first + count; i++)
        {
            var bin = GetBin(_order[i]);
            counts[bin]++;
            mins[bin] = Vector3.Min(mins[bin], boxes[_order[i]].Min);
            maxs[bin] = Vector3.Max(maxs[bin], boxes[_order[i]].Max);
        }

        Span<float> costs = stackalloc float[Bins];
        var (smallest, largest, sum) = (new Vector3(float.MaxValue), new Vector3(float.MinValue), 0);
        for (var i = 0; i < Bins - 1; i++)
        {
            (smallest, largest, sum) = (Vector3.Min(smallest, mins[i]), Vector3.Max(largest, maxs[i]), sum + counts[i]);
            costs[i] = sum > 0 ? sum * Measure(smallest, largest) : 0;
        }

        (smallest, largest, sum) = (new Vector3(float.MaxValue), new Vector3(float.MinValue), 0);
        var (cut, cost) = (0, float.MaxValue);
        for (var i = Bins - 1; i > 0; i--)
        {
            (smallest, largest, sum) = (Vector3.Min(smallest, mins[i]), Vector3.Max(largest, maxs[i]), sum + counts[i]);
            var all = costs[i - 1] + (sum > 0 ? sum * Measure(smallest, largest) : 0);
            if (all < cost)
            {
                (cut, cost) = (i, all);
            }
        }

        var middle = first;
        for (var i = first; i < first + count; i++)
        {
            if (GetBin(_order[i]) < cut)
            {
                (_order[i], _order[middle]) = (_order[middle], _order[i]);
                middle++;
            }
        }

        if (middle == first || middle == first + count)
        {
            middle = first + (count / 2);
        }

        var children = Interlocked.Add(ref _count, 2) - 2;
        _nodes[node] = new Node(min, children, max, 0);
        var (left, right) = (middle - first, first + count - middle);
        if (count > 20000)
        {
            Parallel.Invoke(() => Build(children, first, left, depth + 1, boxes), () => Build(children + 1, middle, right, depth + 1, boxes));
        }
        else
        {
            Build(children, first, left, depth + 1, boxes);
            Build(children + 1, middle, right, depth + 1, boxes);
        }

        int GetBin(int triangle) => Math.Clamp((int)((Get((boxes[triangle].Min + boxes[triangle].Max) / 2, axis) - start) * scale), 0, Bins - 1);
    }
}
