using System.Text.RegularExpressions;
using Microsoft.Xna.Framework;

namespace ModelViewer.Scene;

/// <summary>
/// The animations of a file with the skeleton they were made for, kept to be played by another character.
/// </summary>
public sealed record MoveSet(string Name, IReadOnlyList<ModelNode> Nodes, IReadOnlyList<AnimationClip> Clips)
{
    public static MoveSet From(ModelScene scene)
    {
        return new MoveSet(scene.Name, scene.Nodes, scene.Clips);
    }
}

/// <summary>
/// Plays the animations of one skeleton on another one, whose bones have the same names.
/// It copies how each bone turns, and keeps the lengths of the character, so that a small one does not get the arms of a tall one.
/// </summary>
public sealed partial class MoveTransfer
{
    private const int FewestBones = 3;

    // refuses a skeleton when less than half of its bones are known
    private const float SmallestMatch = 0.5f;

    // refuses a skeleton whose bones point along other axes, because the limbs would turn in the wrong direction
    private const float SmallestLikeness = 0.8f;

    // is what Assimp adds to the name of a bone of an FBX file that it cuts into several nodes
    private const string PivotMark = "_$AssimpFbx$";

    private readonly MoveSet _moves;
    private readonly List<Bone> _bones;
    private readonly Matrix[] _sourceRest;
    private readonly float _bodyRatio;
    private readonly float _boneRatio;

    private MoveTransfer(MoveSet moves, ModelScene target, List<Bone> bones)
    {
        _moves = moves;
        _bones = bones;
        _sourceRest = ModelScene.ComputeMatrices(moves.Nodes, [.. moves.Nodes.Select(node => node.Rest)]);
        var targetRest = ModelScene.ComputeMatrices(target.Nodes, [.. target.Nodes.Select(node => node.Rest)]);
        _bodyRatio = Divide(MeasureSpread(bones.Select(bone => targetRest[bone.Target])), MeasureSpread(bones.Select(bone => _sourceRest[bone.Source])));
        var inner = bones.Where(bone => bone.SourceParent >= 0).ToList();
        _boneRatio = Divide(
            inner.Sum(bone => bone.TargetRest.Translation.Length()), inner.Sum(bone => GetRelative(_sourceRest, bone).Translation.Length()));
    }

    /// <summary>
    /// Compares two skeletons, and gives nothing when the moves of one cannot be played by the other.
    /// </summary>
    public static MoveTransfer? TryCreate(MoveSet moves, ModelScene target)
    {
        var moved = moves.Clips.SelectMany(clip => clip.Channels).Select(channel => channel.Node).Distinct();
        var sources = new Dictionary<string, int>();
        foreach (var name in moved.Select(node => Simplify(moves.Nodes[node].Name)))
        {
            // takes the bone itself, and not one of the nodes that Assimp cuts from it
            var node = Enumerable.Range(0, moves.Nodes.Count)
                .FirstOrDefault(i => !IsPivot(moves.Nodes[i]) && Simplify(moves.Nodes[i].Name) == name, -1);
            if (name.Length > 0 && node >= 0)
            {
                sources.TryAdd(name, node);
            }
        }

        var bones = MatchBones(sources, target);
        var skinBones = target.Parts.SelectMany(part => part.Bones).Select(bone => bone.Node).ToHashSet();
        var targetCount = skinBones.Count > 0 ? skinBones.Count : target.Nodes.Count;
        var matchCount = skinBones.Count > 0 ? bones.Count(bone => skinBones.Contains(bone.Target)) : bones.Count;
        if (matchCount < FewestBones || matchCount < SmallestMatch * Math.Min(sources.Count, targetCount))
        {
            return null;
        }

        var transfer = new MoveTransfer(moves, target, bones);
        return transfer.MeasureLikeness() < SmallestLikeness ? null : transfer;
    }

    /// <summary>
    /// Makes an animation for the target, with a pose at each time where the file gives one.
    /// </summary>
    public AnimationClip Convert(AnimationClip clip)
    {
        var times = clip.KeyTimes.Count > 0 ? clip.KeyTimes : [0];
        var poses = times.Select(time => ConvertPose(clip, time)).ToList();
        var channels = _bones.Select((bone, i) => new AnimationChannel(
            bone.Target,
            [.. times.Select((time, t) => new Key<Vector3>(time, poses[t][i].Position))],
            [.. times.Select((time, t) => new Key<Quaternion>(time, poses[t][i].Rotation))],
            [.. times.Select((time, t) => new Key<Vector3>(time, poses[t][i].Scale))]));
        return new AnimationClip(clip.Name, clip.Duration, [.. channels]);
    }

    /// <summary>
    /// Removes what the tools add to the name of a bone, so that "mixamorig:LeftArm" and "Left_Arm" are the same.
    /// </summary>
    public static string Simplify(string name)
    {
        var pivot = name.IndexOf(PivotMark, StringComparison.Ordinal);
        name = pivot >= 0 ? name[..pivot] : name;
        name = name[(name.LastIndexOfAny([':', '|']) + 1)..];
        return Extras().Replace(name, "").ToLowerInvariant();
    }

    [GeneratedRegex("^mixamorig[0-9]*|[^A-Za-z0-9]")]
    private static partial Regex Extras();

    private static bool IsPivot(ModelNode node)
    {
        return node.Name.Contains(PivotMark, StringComparison.Ordinal);
    }

    private static List<Bone> MatchBones(Dictionary<string, int> sources, ModelScene target)
    {
        var bones = new List<Bone>();
        var matches = new Dictionary<int, int>();
        var isUsed = new HashSet<int>();
        for (var i = 0; i < target.Nodes.Count; i++)
        {
            if (IsPivot(target.Nodes[i]) || !sources.TryGetValue(Simplify(target.Nodes[i].Name), out var source) || !isUsed.Add(source))
            {
                continue;
            }

            // goes up to the closest bone that the two skeletons share, through the nodes that only one of them has
            var between = Matrix.Identity;
            var parent = target.Nodes[i].Parent;
            while (parent >= 0 && !matches.ContainsKey(parent))
            {
                between *= target.Nodes[parent].Rest;
                parent = target.Nodes[parent].Parent;
            }

            matches[i] = source;
            // leaves out a bone behind a node without size, which cannot be placed
            if (between.Determinant() != 0)
            {
                bones.Add(new Bone(source, parent >= 0 ? matches[parent] : -1, i, target.Nodes[i].Rest * between, Matrix.Invert(between)));
            }
        }

        return bones;
    }

    /// <summary>
    /// Places a bone from its parent, or in the space of the model when it has none.
    /// </summary>
    private static Matrix GetRelative(Matrix[] nodes, Bone bone)
    {
        return bone.SourceParent < 0 ? nodes[bone.Source] : nodes[bone.Source] * Matrix.Invert(nodes[bone.SourceParent]);
    }

    private static float MeasureSpread(IEnumerable<Matrix> bones)
    {
        var places = bones.Select(bone => bone.Translation).ToList();
        var center = places.Aggregate(Vector3.Zero, (sum, place) => sum + place) / places.Count;
        return places.Sum(place => Vector3.Distance(place, center));
    }

    private static float Divide(float value, float by)
    {
        return by > 0 && value > 0 ? value / by : 1;
    }

    private static Pose Split(Matrix matrix)
    {
        // keeps a usable pose for a bone that an animation makes disappear with a size of zero
        return matrix.Decompose(out var scale, out var rotation, out var position)
            ? new Pose(position, rotation, scale)
            : new Pose(matrix.Translation, Quaternion.Identity, scale);
    }

    /// <summary>
    /// Tells from -1 to 1 if the bones leave their parents in the same directions.
    /// </summary>
    private float MeasureLikeness()
    {
        var pairs = _bones.Where(bone => bone.SourceParent >= 0)
            .Select(bone => (Source: GetRelative(_sourceRest, bone).Translation * _boneRatio, Target: bone.TargetRest.Translation))
            .ToList();
        // gives more weight to the long bones, because the direction of a tiny one means nothing
        var total = pairs.Sum(pair => pair.Source.Length() * pair.Target.Length());
        return total > 0 ? pairs.Sum(pair => Vector3.Dot(pair.Source, pair.Target)) / total : 1;
    }

    private Pose[] ConvertPose(AnimationClip clip, float time)
    {
        Matrix[] pose = [.. _moves.Nodes.Select(node => node.Rest)];
        clip.Apply(time, pose);
        var nodes = ModelScene.ComputeMatrices(_moves.Nodes, pose);
        return [.. _bones.Select(bone =>
        {
            var from = Split(GetRelative(_sourceRest, bone));
            var to = Split(GetRelative(nodes, bone));
            var rest = Split(bone.TargetRest);
            // moves the body as far as its size allows, and the other bones only when they really move away from their parent
            var position = bone.SourceParent < 0
                ? to.Position * _bodyRatio
                : rest.Position + ((to.Position - from.Position) * _boneRatio);
            var scale = new Vector3(
                rest.Scale.X * Divide(to.Scale.X, from.Scale.X), rest.Scale.Y * Divide(to.Scale.Y, from.Scale.Y), rest.Scale.Z * Divide(to.Scale.Z, from.Scale.Z));
            return Split(
                Matrix.CreateScale(scale) * Matrix.CreateFromQuaternion(to.Rotation) * Matrix.CreateTranslation(position) * bone.FromBetween);
        })];
    }

    /// <summary>
    /// A bone that the two skeletons share. The parent is the closest one that they share too.
    /// </summary>
    private sealed record Bone(int Source, int SourceParent, int Target, Matrix TargetRest, Matrix FromBetween);

    private readonly record struct Pose(Vector3 Position, Quaternion Rotation, Vector3 Scale);
}
