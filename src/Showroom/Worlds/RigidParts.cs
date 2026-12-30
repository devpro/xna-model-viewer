using Microsoft.Xna.Framework;
using ModelViewer.Scene;

namespace Showroom.Worlds;

/// <summary>
/// Melts the parts of an animated model that always move together, because a machine made of thousands of small parts asks for as many draws.
/// </summary>
public static class RigidParts
{
    /// <summary>
    /// Gives what never moves, already in its place, and what moves, with one part for each surface of each node that has an animation.
    /// </summary>
    public static (ModelScene Still, ModelScene Moving) Split(ModelScene model)
    {
        var clip = model.Clips[0];
        var moving = clip.Channels.Where(IsMoving).Select(channel => channel.Node).ToHashSet();
        var pose = model.Nodes.Select(node => node.Rest).ToArray();
        clip.Apply(0, pose);
        // finds for each node the closest one above it that moves, and its place from there
        var anchors = new int[pose.Length];
        var places = new Matrix[pose.Length];
        for (var i = 0; i < pose.Length; i++)
        {
            var parent = model.Nodes[i].Parent;
            anchors[i] = moving.Contains(i) ? i : parent < 0 ? -1 : anchors[parent];
            places[i] = moving.Contains(i) ? Matrix.Identity : parent < 0 ? pose[i] : pose[i] * places[parent];
        }

        var parts = model.Parts.Where(part => part.Indices.Length > 0).GroupBy(part => (Anchor: anchors[part.Node], Material: part.Material), new GroupComparer())
            .AsParallel().AsOrdered().Select(group => Melt(group.Key.Anchor, group.Key.Material, [.. group], places)).ToList();
        return (
            new ModelScene(model.Name, [new ModelNode(model.Name, -1, Matrix.Identity)], [.. parts.Where(part => part.Node < 0).Select(part => part with { Node = 0 })], [], []),
            new ModelScene(model.Name, model.Nodes, [.. parts.Where(part => part.Node >= 0)], [clip], []));
    }

    // leaves out the many nodes whose keys all hold the same place
    private static bool IsMoving(AnimationChannel channel)
    {
        return channel.Positions.Any(key => key.Value != channel.Positions[0].Value)
               || channel.Rotations.Any(key => key.Value != channel.Rotations[0].Value)
               || channel.Scales.Any(key => key.Value != channel.Scales[0].Value);
    }

    private static ModelPart Melt(int anchor, ModelMaterial material, ModelPart[] parts, Matrix[] places)
    {
        var vertices = new List<ModelVertex>(parts.Sum(part => part.Vertices.Length));
        var indices = new List<int>(parts.Sum(part => part.Indices.Length));
        foreach (var part in parts)
        {
            var (place, start) = (places[part.Node], vertices.Count);
            vertices.AddRange(part.Vertices.Select(vertex => vertex with
            {
                Position = Vector3.Transform(vertex.Position, place),
                Normal = Vector3.TransformNormal(vertex.Normal, place) is var normal && normal.LengthSquared() > 0 ? Vector3.Normalize(normal) : Vector3.Up
            }));
            indices.AddRange(part.Indices.Select(index => index + start));
        }

        return new ModelPart(material.Name, anchor, [.. vertices], [.. indices], material, [], []);
    }

    private sealed class GroupComparer : IEqualityComparer<(int Anchor, ModelMaterial Material)>
    {
        // compares the objects, because comparing all that a material holds is slow
        public bool Equals((int Anchor, ModelMaterial Material) x, (int Anchor, ModelMaterial Material) y)
        {
            return x.Anchor == y.Anchor && ReferenceEquals(x.Material, y.Material);
        }

        public int GetHashCode((int Anchor, ModelMaterial Material) obj)
        {
            return HashCode.Combine(obj.Anchor, System.Runtime.CompilerServices.RuntimeHelpers.GetHashCode(obj.Material));
        }
    }
}
