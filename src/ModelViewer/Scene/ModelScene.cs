using Microsoft.Xna.Framework;

namespace ModelViewer.Scene;

public sealed record ModelNode(string Name, int Parent, Matrix Rest)
{
    /// <summary>
    /// Gets if the file shows the node when nothing is played.
    /// </summary>
    public bool IsVisible { get; init; } = true;
}

/// <summary>
/// Moves the vertices from the space of the mesh to the space of a node.
/// </summary>
public sealed record ModelBone(int Node, Matrix Offset);

/// <summary>
/// The up to four bones that a vertex follows. An unused slot has no weight.
/// </summary>
public record struct BoneWeights(int Bone0, int Bone1, int Bone2, int Bone3, Vector4 Weights);

/// <summary>
/// Another shape of a part, such as a smile: how far each vertex moves, and how much of it shows when nothing is played.
/// </summary>
public sealed record ModelMorph(string Name, float Weight, Vector3[] Moves, Vector3[] NormalMoves);

/// <summary>
/// The triangles of one mesh, with one material. A part without a bone follows its node.
/// </summary>
public sealed record ModelPart(
    string Name, int Node, ModelVertex[] Vertices, int[] Indices, ModelMaterial Material, ModelBone[] Bones, BoneWeights[] Weights)
{
    public bool IsSkinned => Bones.Length > 0;

    public IReadOnlyList<ModelMorph> Morphs { get; init; } = [];

    /// <summary>
    /// Repeats the part at many places of its node, as a file does for a forest made of one tree.
    /// </summary>
    public ModelPart Repeat(IReadOnlyList<Matrix> places)
    {
        // keeps the normals at a right angle when a copy is stretched on one axis. A flat copy has no inverse.
        Matrix[] turns = [.. places.Select(place => place.Determinant() == 0 ? place : Matrix.Transpose(Matrix.Invert(place)))];
        return this with
        {
            Vertices = [.. places.SelectMany((place, i) => Vertices.Select(vertex => vertex with
            {
                Position = Vector3.Transform(vertex.Position, place), Normal = Turn(vertex.Normal, turns[i])
            }))],
            Indices = [.. places.SelectMany((_, i) => Indices.Select(index => index + (i * Vertices.Length)))],
            Morphs = [.. Morphs.Select(morph => morph with
            {
                Moves = [.. places.SelectMany(place => morph.Moves.Select(move => Vector3.TransformNormal(move, place)))],
                NormalMoves = [.. turns.SelectMany(turn => morph.NormalMoves.Select(move => Vector3.TransformNormal(move, turn)))]
            })]
        };

        static Vector3 Turn(Vector3 normal, Matrix turn)
        {
            var result = Vector3.TransformNormal(normal, turn);
            return result.LengthSquared() > 0 ? Vector3.Normalize(result) : normal;
        }
    }
}

/// <summary>
/// One of the versions of a model, such as a paint of a car: a material for each part, in the order of the parts.
/// </summary>
public sealed record ModelVariant(string Name, IReadOnlyList<ModelMaterial> Materials);

/// <summary>
/// A model in memory, whatever the format of its file. Needs no graphics device.
/// </summary>
public sealed class ModelScene
{
    public ModelScene(
        string name, IReadOnlyList<ModelNode> nodes, IReadOnlyList<ModelPart> parts, IReadOnlyList<AnimationClip> clips,
        IReadOnlyList<string> warnings)
    {
        Name = name;
        Nodes = nodes;
        Parts = parts;
        Clips = clips;
        Warnings = warnings;
        Bounds = ComputeBounds(ComputeMatrices([.. nodes.Select(node => node.Rest)]));
    }

    public string Name { get; }

    /// <summary>
    /// Gets the nodes, with every parent before its children.
    /// </summary>
    public IReadOnlyList<ModelNode> Nodes { get; }

    /// <summary>
    /// Gets the parts. There is none in a file that only holds animations for another one.
    /// </summary>
    public IReadOnlyList<ModelPart> Parts { get; }

    public IReadOnlyList<AnimationClip> Clips { get; }

    /// <summary>
    /// Gets the lamps that come with the model.
    /// </summary>
    public IReadOnlyList<ModelLamp> Lamps { get; init; } = [];

    /// <summary>
    /// Gets the versions of the model, or nothing when there is only one.
    /// </summary>
    public IReadOnlyList<ModelVariant> Variants { get; init; } = [];

    /// <summary>
    /// Gets the place of the version that the file shows first.
    /// </summary>
    public int FirstVariant => Math.Max(0, Variants.ToList().FindIndex(IsFirst));

    /// <summary>
    /// Gets the materials of all the versions.
    /// </summary>
    public IEnumerable<ModelMaterial> Materials =>
        Parts.Select(part => part.Material).Concat(Variants.SelectMany(variant => variant.Materials)).Distinct<ModelMaterial>(ReferenceEqualityComparer.Instance);

    /// <summary>
    /// Gets what the file asks for and the viewer does not show.
    /// </summary>
    public IReadOnlyList<string> Warnings { get; }

    /// <summary>
    /// Gets the box around the model at rest.
    /// </summary>
    public BoundingBox Bounds { get; }

    public int VertexCount => Parts.Sum(part => part.Vertices.Length);

    public int TriangleCount => Parts.Sum(part => part.Indices.Length / 3);

    public int BoneCount => Parts.SelectMany(part => part.Bones).Select(bone => bone.Node).Distinct().Count();

    private bool IsFirst(ModelVariant variant)
    {
        return variant.Materials.Zip(Parts, (material, part) => ReferenceEquals(material, part.Material)).All(isSame => isSame);
    }

    /// <summary>
    /// Places every node in the space of the model.
    /// </summary>
    public Matrix[] ComputeMatrices(Matrix[] pose)
    {
        return ComputeMatrices(Nodes, pose);
    }

    public static Matrix[] ComputeMatrices(IReadOnlyList<ModelNode> nodes, Matrix[] pose)
    {
        var matrices = new Matrix[pose.Length];
        for (var i = 0; i < pose.Length; i++)
        {
            var parent = nodes[i].Parent;
            matrices[i] = parent < 0 ? pose[i] : pose[i] * matrices[parent];
        }

        return matrices;
    }

    /// <summary>
    /// Gets the matrices of the nodes at a time of an animation, or at rest without one.
    /// </summary>
    public Matrix[] Animate(AnimationClip? clip, float time)
    {
        Matrix[] pose = [.. Nodes.Select(node => node.Rest)];
        clip?.Apply(time, pose);
        return ComputeMatrices(pose);
    }

    /// <summary>
    /// Tells for each node if it shows at a time of an animation. A hidden node hides all that is under it.
    /// </summary>
    public bool[] AnimateVisibility(AnimationClip? clip, float time)
    {
        bool[] visible = [.. Nodes.Select(node => node.IsVisible)];
        clip?.ApplyVisibility(time, visible);
        for (var i = 0; i < visible.Length; i++)
        {
            visible[i] &= Nodes[i].Parent < 0 || visible[Nodes[i].Parent];
        }

        return visible;
    }

    /// <summary>
    /// Gets for each part how much of each of its other shapes shows at a time of an animation.
    /// </summary>
    public float[][] AnimateMorphs(AnimationClip? clip, float time)
    {
        float[][] weights = [.. Parts.Select(part => part.Morphs.Select(morph => morph.Weight).ToArray())];
        clip?.ApplyMorphs(time, weights);
        return weights;
    }

    /// <summary>
    /// Mixes the shapes of a part. It comes before the bones, because a smile follows the head.
    /// </summary>
    public static void Morph(ModelPart part, float[] weights, ModelVertex[] result)
    {
        part.Vertices.CopyTo(result, 0);
        for (var m = 0; m < part.Morphs.Count; m++)
        {
            var (morph, weight) = (part.Morphs[m], weights[m]);
            if (weight == 0)
            {
                continue;
            }

            for (var i = 0; i < result.Length; i++)
            {
                result[i] = result[i] with
                {
                    Position = result[i].Position + (morph.Moves[i] * weight),
                    Normal = result[i].Normal + (morph.NormalMoves[i] * weight)
                };
            }
        }
    }

    /// <summary>
    /// Moves the vertices of a part with its bones.
    /// Runs on the processor, because the SkinnedEffect of MonoGame stops at 72 bones and many characters have more.
    /// </summary>
    public static void Skin(ModelPart part, Matrix[] nodes, ModelVertex[] result)
    {
        Skin(part, nodes, part.Vertices, result);
    }

    /// <summary>
    /// Moves vertices that already have another shape.
    /// </summary>
    public static void Skin(ModelPart part, Matrix[] nodes, ModelVertex[] vertices, ModelVertex[] result)
    {
        var bones = new Matrix[part.Bones.Length];
        for (var i = 0; i < bones.Length; i++)
        {
            bones[i] = part.Bones[i].Offset * nodes[part.Bones[i].Node];
        }

        for (var i = 0; i < result.Length; i++)
        {
            var source = vertices[i];
            var weights = part.Weights[i];
            var total = weights.Weights.X + weights.Weights.Y + weights.Weights.Z + weights.Weights.W;
            if (total <= 0)
            {
                // follows the node, because no bone holds this vertex
                result[i] = source with
                {
                    Position = Vector3.Transform(source.Position, nodes[part.Node]),
                    Normal = Normalize(Vector3.TransformNormal(source.Normal, nodes[part.Node]))
                };
                continue;
            }

            var position = Vector3.Zero;
            var normal = Vector3.Zero;
            Add(weights.Bone0, weights.Weights.X / total);
            Add(weights.Bone1, weights.Weights.Y / total);
            Add(weights.Bone2, weights.Weights.Z / total);
            Add(weights.Bone3, weights.Weights.W / total);
            result[i] = source with { Position = position, Normal = Normalize(normal) };

            void Add(int bone, float weight)
            {
                if (weight > 0)
                {
                    position += Vector3.Transform(source.Position, bones[bone]) * weight;
                    normal += Vector3.TransformNormal(source.Normal, bones[bone]) * weight;
                }
            }
        }
    }

    private static Vector3 Normalize(Vector3 value)
    {
        return value.LengthSquared() > 0 ? Vector3.Normalize(value) : Vector3.Up;
    }

    private BoundingBox ComputeBounds(Matrix[] nodes)
    {
        if (Parts.Count == 0)
        {
            return new BoundingBox(Vector3.Zero, Vector3.Zero);
        }

        var (min, max) = (new Vector3(float.MaxValue), new Vector3(float.MinValue));
        foreach (var part in Parts)
        {
            var vertices = part.Vertices;
            var world = nodes[part.Node];
            if (part.Morphs.Count > 0)
            {
                vertices = new ModelVertex[part.Vertices.Length];
                Morph(part, [.. part.Morphs.Select(morph => morph.Weight)], vertices);
            }

            if (part.IsSkinned)
            {
                var skinned = new ModelVertex[part.Vertices.Length];
                Skin(part, nodes, vertices, skinned);
                vertices = skinned;
                world = Matrix.Identity;
            }

            foreach (var vertex in vertices)
            {
                var position = Vector3.Transform(vertex.Position, world);
                min = Vector3.Min(min, position);
                max = Vector3.Max(max, position);
            }
        }

        return new BoundingBox(min, max);
    }
}
