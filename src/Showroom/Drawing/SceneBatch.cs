using Microsoft.Xna.Framework;
using ModelViewer.Scene;
using Showroom.Worlds;

namespace Showroom.Drawing;

/// <summary>
/// Triangles that are drawn together: many copies of a model, or many small pieces with the same surface.
/// </summary>
public sealed record SceneBatch(ModelVertex[] Vertices, int[] Indices, ModelMaterial Material, Matrix[] Places, BoundingBox Bounds)
{
    /// <summary>
    /// Gets if the triangles are drawn for the eye.
    /// </summary>
    public bool IsSeen { get; init; } = true;

    /// <summary>
    /// Gets if the triangles are drawn for the sun.
    /// </summary>
    public bool HasShadow { get; init; } = true;
}

/// <summary>
/// Groups what never moves, because a graphics card draws a few large groups much faster than thousands of small ones.
/// </summary>
public static class SceneBatcher
{
    // draws a model as copies from this number on, and melts it with its neighbors below
    private const int FewestCopies = 3;

    // melts a small model in any case, because one more draw costs more than its few triangles
    private const int SmallestCopy = 1500;

    // cuts a scene in this number of squares along the reach of the shadows, so that what is behind the eye is left out
    private const float CellsInRange = 2.5f;

    public static List<SceneBatch> Build(World world)
    {
        var cell = world.Mood.ShadowRange / CellsInRange;
        var batches = new List<SceneBatch>();
        // casts the shadows of all the full surfaces at once, because the sun does not see their images
        var shadow = new ModelMaterial("shadow") { AlphaMode = AlphaMode.Opaque };
        var pieces = new Dictionary<(ModelMaterial, int, int), (List<ModelVertex> Vertices, List<int> Indices)>(new PieceComparer());
        foreach (var group in world.Props.GroupBy<Prop, ModelScene>(prop => prop.Model, ReferenceEqualityComparer.Instance))
        {
            var places = group.Select(prop => prop.Place).ToList();
            foreach (var (part, node) in Freeze(group.Key))
            {
                // keeps glass and water apart, because they are drawn from the back to the front
                if ((places.Count >= FewestCopies && part.Vertices.Length >= SmallestCopy) || part.Material.AlphaMode == AlphaMode.Blend)
                {
                    foreach (var copies in places.Select(place => node * place).GroupBy(place => GetCell(place.Translation, cell)))
                    {
                        Matrix[] all = [.. copies];
                        batches.Add(new SceneBatch(part.Vertices, part.Indices, part.Material, all, all.Select(place => Measure(part.Vertices, place)).Aggregate(BoundingBox.CreateMerged)));
                    }

                    continue;
                }

                foreach (var place in places.Select(place => node * place))
                {
                    var isFull = IsFull(world, part.Material);
                    ModelVertex[] vertices = [.. part.Vertices.Select(vertex => vertex with
                    {
                        Position = Vector3.Transform(vertex.Position, place), Normal = Normalize(Vector3.TransformNormal(vertex.Normal, place))
                    })];
                    var box = Measure(vertices, Matrix.Identity);
                    if (MathF.Max(box.Max.X - box.Min.X, box.Max.Z - box.Min.Z) <= cell)
                    {
                        foreach (var material in isFull ? new[] { part.Material, shadow } : [part.Material])
                        {
                            var piece = GetPiece(material, (box.Min + box.Max) / 2);
                            var start = piece.Vertices.Count;
                            piece.Vertices.AddRange(vertices);
                            piece.Indices.AddRange(part.Indices.Select(index => index + start));
                        }

                        continue;
                    }

                    // cuts a large ground, or all of it would be drawn for the few meters in front of the eye
                    var moved = new Dictionary<(int, List<ModelVertex>), int>();
                    for (var i = 0; i + 2 < part.Indices.Length; i += 3)
                    {
                        var (a, b, c) = (part.Indices[i], part.Indices[i + 1], part.Indices[i + 2]);
                        var center = (vertices[a].Position + vertices[b].Position + vertices[c].Position) / 3;
                        foreach (var (material, index) in (isFull ? new[] { part.Material, shadow } : [part.Material]).SelectMany(material => new[] { (material, a), (material, b), (material, c) }))
                        {
                            var piece = GetPiece(material, center);
                            if (!moved.TryGetValue((index, piece.Vertices), out var there))
                            {
                                there = piece.Vertices.Count;
                                moved[(index, piece.Vertices)] = there;
                                piece.Vertices.Add(vertices[index]);
                            }

                            piece.Indices.Add(there);
                        }
                    }
                }
            }
        }

        batches.AddRange(pieces.Select(piece =>
        {
            ModelVertex[] vertices = [.. piece.Value.Vertices];
            return new SceneBatch(vertices, [.. piece.Value.Indices], piece.Key.Item1, [Matrix.Identity], Measure(vertices, Matrix.Identity))
            {
                IsSeen = !ReferenceEquals(piece.Key.Item1, shadow),
                HasShadow = ReferenceEquals(piece.Key.Item1, shadow) || !IsFull(world, piece.Key.Item1)
            };
        }));
        return batches;

        (List<ModelVertex> Vertices, List<int> Indices) GetPiece(ModelMaterial material, Vector3 center)
        {
            var (x, z) = GetCell(center, cell);
            if (!pieces.TryGetValue((material, x, z), out var piece))
            {
                piece = ([], []);
                pieces[(material, x, z)] = piece;
            }

            return piece;
        }
    }

    /// <summary>
    /// Gives the visible parts of a model at rest, each with the place of its node.
    /// </summary>
    public static IEnumerable<(ModelPart Part, Matrix Node)> Freeze(ModelScene model)
    {
        var nodes = model.ComputeMatrices([.. model.Nodes.Select(node => node.Rest)]);
        var visible = model.AnimateVisibility(null, 0);
        foreach (var part in model.Parts.Where(part => visible[part.Node] && part.Indices.Length > 0))
        {
            if (!part.IsSkinned)
            {
                yield return (part, nodes[part.Node]);
                continue;
            }

            var vertices = new ModelVertex[part.Vertices.Length];
            ModelScene.Skin(part, nodes, vertices);
            yield return (part with { Vertices = vertices, Bones = [], Weights = [] }, Matrix.Identity);
        }
    }

    public static BoundingBox Measure(ModelVertex[] vertices, Matrix place)
    {
        var (min, max) = (new Vector3(float.MaxValue), new Vector3(float.MinValue));
        foreach (var vertex in vertices)
        {
            var position = Vector3.Transform(vertex.Position, place);
            min = Vector3.Min(min, position);
            max = Vector3.Max(max, position);
        }

        return new BoundingBox(min, max);
    }

    private static bool IsFull(World world, ModelMaterial material)
    {
        return material.AlphaMode == AlphaMode.Opaque && world.GetLook(material) is { HasShadow: true, Wind: 0 };
    }

    private static Vector3 Normalize(Vector3 value) => value.LengthSquared() > 0 ? Vector3.Normalize(value) : Vector3.Up;

    private static (int X, int Z) GetCell(Vector3 place, float cell) => ((int)MathF.Floor(place.X / cell), (int)MathF.Floor(place.Z / cell));

    private sealed class PieceComparer : IEqualityComparer<(ModelMaterial Material, int X, int Z)>
    {
        // compares the objects, because comparing all that a material holds is slow
        public bool Equals((ModelMaterial Material, int X, int Z) x, (ModelMaterial Material, int X, int Z) y)
        {
            return ReferenceEquals(x.Material, y.Material) && x.X == y.X && x.Z == y.Z;
        }

        public int GetHashCode((ModelMaterial Material, int X, int Z) obj)
        {
            return HashCode.Combine(System.Runtime.CompilerServices.RuntimeHelpers.GetHashCode(obj.Material), obj.X, obj.Z);
        }
    }
}
