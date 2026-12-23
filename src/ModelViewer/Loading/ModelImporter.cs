using Assimp;
using Assimp.Configs;
using Microsoft.Xna.Framework;
using ModelViewer.Scene;
using Matrix = Microsoft.Xna.Framework.Matrix;
using Quaternion = Microsoft.Xna.Framework.Quaternion;

namespace ModelViewer.Loading;

/// <summary>
/// Tells why a file cannot be shown.
/// </summary>
public sealed class ModelLoadException(string message, Exception? inner = null) : Exception(message, inner);

/// <summary>
/// Reads a model at runtime with Assimp, and hides the differences between the formats.
/// </summary>
public sealed class ModelImporter
{
    private const PostProcessSteps Steps =
        PostProcessSteps.Triangulate | PostProcessSteps.SortByPrimitiveType | PostProcessSteps.GenerateSmoothNormals
        | PostProcessSteps.JoinIdenticalVertices | PostProcessSteps.LimitBoneWeights | PostProcessSteps.FlipUVs;

    // keeps the edges of a box sharp when the file has no normals
    private const float SmoothingAngle = 66;

    // is the rate that Assimp documents for a file that gives none
    private const double DefaultTicksPerSecond = 25;

    private readonly string _folder;
    private readonly string _fileName;
    private readonly Assimp.Scene _scene;
    private readonly List<ModelNode> _nodes = [];
    private readonly Dictionary<string, int> _nodeIndices = [];
    private readonly List<(int Node, int Mesh)> _meshes = [];
    private readonly Dictionary<string, ModelImage?> _images = [];
    private readonly List<string> _warnings = [];

    private ModelImporter(Assimp.Scene scene, string path)
    {
        _scene = scene;
        _folder = Path.GetDirectoryName(Path.GetFullPath(path))!;
        _fileName = Path.GetFileName(path);
    }

    public static ModelScene Load(string path)
    {
        if (!File.Exists(path))
        {
            throw new ModelLoadException($"File not found: {path}");
        }

        try
        {
            using var context = new AssimpContext();
            context.SetConfig(new NormalSmoothingAngleConfig(SmoothingAngle));
            var scene = context.ImportFile(path, Steps);
            return new ModelImporter(scene, path).Convert();
        }
        catch (AssimpException exception)
        {
            throw new ModelLoadException($"Cannot read {Path.GetFileName(path)}: {exception.Message}", exception);
        }
    }

    // turns the column vectors of Assimp into the row vectors of MonoGame
    private static Matrix ToMatrix(System.Numerics.Matrix4x4 value)
    {
        return System.Numerics.Matrix4x4.Transpose(value);
    }

    private ModelScene Convert()
    {
        AddNode(_scene.RootNode, -1);
        var materials = _scene.Materials.Select(ReadMaterial).ToList();
        var parts = _meshes
            .Where(entry => _scene.Meshes[entry.Mesh].PrimitiveType.HasFlag(PrimitiveType.Triangle))
            .Select(entry => ReadPart(entry.Node, _scene.Meshes[entry.Mesh], materials))
            .ToList();
        if (parts.Count == 0)
        {
            throw new ModelLoadException($"{_fileName} has no triangle: it may hold only animations, points or lines");
        }

        var scene = new ModelScene(_fileName, _nodes, parts, [.. _scene.Animations.Select(ReadClip)], [.. _warnings.Distinct()]);
        // stops here on a damaged file, because the camera cannot frame such a size
        if (!float.IsFinite((scene.Bounds.Max - scene.Bounds.Min).Length()))
        {
            throw new ModelLoadException($"{_fileName} has positions that are not valid");
        }

        return scene;
    }

    private void AddNode(Node node, int parent)
    {
        var index = _nodes.Count;
        _nodes.Add(new ModelNode(node.Name, parent, ToMatrix(node.Transform)));
        _nodeIndices.TryAdd(node.Name, index);
        _meshes.AddRange(node.MeshIndices.Select(mesh => (index, mesh)));
        foreach (var child in node.Children)
        {
            AddNode(child, index);
        }
    }

    private ModelPart ReadPart(int node, Mesh mesh, List<ModelMaterial> materials)
    {
        if (mesh.MeshAnimationAttachmentCount > 0)
        {
            _warnings.Add("Morph targets are not played");
        }

        var colors = mesh.HasVertexColors(0) ? mesh.VertexColorChannels[0] : null;
        // ignores colors that are all black, which some exporters write for a mesh that nobody painted
        var hasColors = colors is not null && colors.Exists(color => color.X > 0 || color.Y > 0 || color.Z > 0);
        var coordinates = mesh.HasTextureCoords(0) ? mesh.TextureCoordinateChannels[0] : null;
        var vertices = new ModelVertex[mesh.VertexCount];
        for (var i = 0; i < vertices.Length; i++)
        {
            vertices[i] = new ModelVertex(
                mesh.Vertices[i],
                mesh.HasNormals ? mesh.Normals[i] : Vector3.Up,
                hasColors ? new Color(colors![i].X, colors[i].Y, colors[i].Z) : Color.White,
                coordinates is null ? Vector2.Zero : new Vector2(coordinates[i].X, coordinates[i].Y));
        }

        int[] indices = [.. mesh.Faces.Where(face => face.IndexCount == 3).SelectMany(face => face.Indices)];
        var (bones, weights) = ReadBones(mesh);
        return new ModelPart(mesh.Name, node, vertices, indices, materials[mesh.MaterialIndex], bones, weights);
    }

    private (ModelBone[] Bones, BoneWeights[] Weights) ReadBones(Mesh mesh)
    {
        if (!mesh.HasBones)
        {
            return ([], []);
        }

        var bones = new List<ModelBone>();
        var weights = new BoneWeights[mesh.VertexCount];
        foreach (var bone in mesh.Bones)
        {
            if (!_nodeIndices.TryGetValue(bone.Name, out var node))
            {
                _warnings.Add($"Bone without a node: {bone.Name}");
                continue;
            }

            foreach (var weight in bone.VertexWeights.Where(weight => weight.Weight > 0))
            {
                AddWeight(ref weights[weight.VertexID], bones.Count, weight.Weight);
            }

            bones.Add(new ModelBone(node, ToMatrix(bone.OffsetMatrix)));
        }

        return ([.. bones], weights);
    }

    private static void AddWeight(ref BoneWeights vertex, int bone, float weight)
    {
        var weights = vertex.Weights;
        if (weights.X <= 0)
        {
            weights.X = weight;
            vertex.Bone0 = bone;
        }
        else if (weights.Y <= 0)
        {
            weights.Y = weight;
            vertex.Bone1 = bone;
        }
        else if (weights.Z <= 0)
        {
            weights.Z = weight;
            vertex.Bone2 = bone;
        }
        else if (weights.W <= 0)
        {
            weights.W = weight;
            vertex.Bone3 = bone;
        }

        vertex.Weights = weights;
    }

    private ModelMaterial ReadMaterial(Material material)
    {
        ModelImage? image = null;
        // reads the PBR slot too, because recent exporters leave the classic one empty
        if (material.GetMaterialTexture(TextureType.Diffuse, 0, out var slot) || material.GetMaterialTexture(TextureType.BaseColor, 0, out slot))
        {
            image = ReadImage(slot.FilePath);
        }

        var color = material.HasColorDiffuse
            ? new Vector3(material.ColorDiffuse.X, material.ColorDiffuse.Y, material.ColorDiffuse.Z)
            : Vector3.One;
        // shows the image as it is when the color would turn it black
        if (image is not null && color == Vector3.Zero)
        {
            color = Vector3.One;
        }

        // takes zero as opaque, because some exporters write the transparency in the place of the opacity
        var opacity = material is { HasOpacity: true, Opacity: > 0 } ? MathHelper.Clamp(material.Opacity, 0, 1) : 1;
        return new ModelMaterial(material.Name, color, opacity, image);
    }

    private ModelImage? ReadImage(string path)
    {
        if (string.IsNullOrWhiteSpace(path))
        {
            return null;
        }

        if (!_images.TryGetValue(path, out var image))
        {
            image = _scene.GetEmbeddedTexture(path) is { } embedded ? ReadEmbeddedImage(path, embedded) : ReadImageFile(path);
            _images[path] = image;
        }

        return image;
    }

    private static ModelImage ReadEmbeddedImage(string name, EmbeddedTexture texture)
    {
        return texture.IsCompressed
            ? new ModelImage(name, texture.CompressedData)
            : new ModelImage(
                name, [], [.. texture.NonCompressedData.Select(texel => new Color(texel.R, texel.G, texel.B, texel.A))],
                texture.Width, texture.Height);
    }

    private ModelImage? ReadImageFile(string path)
    {
        // falls back on the image named after the model, as Quake models do without naming it
        if ((TextureFinder.Find(_folder, path) ?? TextureFinder.Find(_folder, _fileName)) is { } file)
        {
            return new ModelImage(file, File.ReadAllBytes(file));
        }

        _warnings.Add($"Texture not found, or in a format that is not read: {path}");
        return null;
    }

    private AnimationClip ReadClip(Animation animation, int index)
    {
        if (animation.MeshMorphAnimationChannelCount > 0)
        {
            _warnings.Add("Morph targets are not played");
        }

        var rate = animation.TicksPerSecond > 0 ? animation.TicksPerSecond : DefaultTicksPerSecond;
        var channels = animation.NodeAnimationChannels
            .Where(channel => _nodeIndices.ContainsKey(channel.NodeName))
            .Select(channel => new AnimationChannel(
                _nodeIndices[channel.NodeName],
                [.. channel.PositionKeys.Select(key => new Key<Vector3>(ToSeconds(key.Time), key.Value))],
                [.. channel.RotationKeys.Select(key => new Key<Quaternion>(ToSeconds(key.Time), key.Value))],
                [.. channel.ScalingKeys.Select(key => new Key<Vector3>(ToSeconds(key.Time), key.Value))]))
            .ToList();
        var name = string.IsNullOrWhiteSpace(animation.Name) ? $"Animation {index + 1}" : animation.Name;
        return new AnimationClip(name, ToSeconds(animation.DurationInTicks), channels);

        float ToSeconds(double ticks) => (float)(ticks / rate);
    }
}
