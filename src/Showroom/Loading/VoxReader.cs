using Microsoft.Xna.Framework;
using ModelViewer.Loading;
using ModelViewer.Scene;

namespace Showroom.Loading;

/// <summary>
/// A block of colored cubes. A cube without a color is empty.
/// </summary>
public sealed class VoxelGrid(int width, int height, int depth)
{
    private readonly Color[] _cubes = new Color[width * height * depth];

    public int Width { get; } = width;

    public int Height { get; } = height;

    public int Depth { get; } = depth;

    public Color this[int x, int y, int z]
    {
        get => x >= 0 && y >= 0 && z >= 0 && x < Width && y < Height && z < Depth ? _cubes[x + (Width * (y + (Height * z)))] : default;
        set
        {
            // ignores a cube out of the block, because the file can be wrong
            if (x >= 0 && y >= 0 && z >= 0 && x < Width && y < Height && z < Depth)
            {
                _cubes[x + (Width * (y + (Height * z)))] = value;
            }
        }
    }

    public bool IsFull(int x, int y, int z)
    {
        return this[x, y, z].A > 0;
    }
}

/// <summary>
/// Reads the blocks of MagicaVoxel (.vox), and makes a shape that only has the faces that can be seen.
/// </summary>
public static class VoxReader
{
    private const int HeaderSize = 8;

    // is the limit of the format
    private const int LargestSide = 256;

    // darkens a corner once for each cube that touches it, which makes the shapes readable without any texture
    private static readonly float[] s_corners = [0.55f, 0.72f, 0.87f, 1];

    private static readonly (int X, int Y, int Z)[] s_faces = [(1, 0, 0), (-1, 0, 0), (0, 1, 0), (0, -1, 0), (0, 0, 1), (0, 0, -1)];

    /// <summary>
    /// Reads the first block of a file, with its top along Y.
    /// The function can give another color for a number of the palette, or a clear one to leave the cube out.
    /// </summary>
    public static VoxelGrid Read(byte[] file, Func<int, Color, Point3, Color>? recolor = null)
    {
        using var reader = new BinaryReader(new MemoryStream(file));
        if (file.Length < HeaderSize || !reader.ReadBytes(4).SequenceEqual("VOX "u8.ToArray()))
        {
            throw new ModelLoadException("not a file of MagicaVoxel");
        }

        reader.ReadInt32();
        (int X, int Y, int Z)? size = null;
        byte[]? cubes = null;
        Color[]? palette = null;
        while (reader.BaseStream.Position + 12 <= file.Length)
        {
            var name = new string(reader.ReadChars(4));
            var length = reader.ReadInt32();
            reader.ReadInt32();
            if (name == "MAIN")
            {
                continue;
            }

            var data = reader.ReadBytes(length);
            if (name == "SIZE" && size is null)
            {
                size = (BitConverter.ToInt32(data, 0), BitConverter.ToInt32(data, 4), BitConverter.ToInt32(data, 8));
            }
            else if (name == "XYZI" && cubes is null)
            {
                cubes = data[4..];
            }
            else if (name == "RGBA")
            {
                palette = [.. Enumerable.Range(0, 256).Select(i => new Color(data[i * 4], data[(i * 4) + 1], data[(i * 4) + 2]))];
            }
        }

        if (size is not { } box || cubes is null || palette is null)
        {
            throw new ModelLoadException("a part of the file is missing");
        }

        if (box.X is < 1 or > LargestSide || box.Y is < 1 or > LargestSide || box.Z is < 1 or > LargestSide)
        {
            throw new ModelLoadException("the size of the block is wrong");
        }

        // turns the block, because the top of the file is Z
        var grid = new VoxelGrid(box.X, box.Z, box.Y);
        for (var i = 0; i + 3 < cubes.Length; i += 4)
        {
            var place = new Point3(cubes[i], cubes[i + 2], box.Y - 1 - cubes[i + 1]);
            var number = cubes[i + 3];
            var color = palette[Math.Max(0, number - 1)];
            grid[place.X, place.Y, place.Z] = recolor?.Invoke(number, color, place) ?? color;
        }

        return grid;
    }

    /// <summary>
    /// Makes the shape of a block, with its middle at zero and its bottom on the ground.
    /// </summary>
    public static ModelScene Build(string name, VoxelGrid grid, ModelMaterial material)
    {
        var vertices = new List<ModelVertex>();
        var indices = new List<int>();
        var origin = new Vector3(grid.Width / 2f, 0, grid.Depth / 2f);
        var open = FindOpen(grid);
        for (var z = 0; z < grid.Depth; z++)
        {
            for (var y = 0; y < grid.Height; y++)
            {
                for (var x = 0; x < grid.Width; x++)
                {
                    if (!grid.IsFull(x, y, z))
                    {
                        continue;
                    }

                    foreach (var face in s_faces)
                    {
                        // leaves out the bottom, because it lies on the ground, and the holes that nothing opens
                        if (y + face.Y >= 0 && !grid.IsFull(x + face.X, y + face.Y, z + face.Z) && open.Contains(x + face.X, y + face.Y, z + face.Z))
                        {
                            AddFace(grid, (x, y, z), face, origin, vertices, indices);
                        }
                    }
                }
            }
        }

        return new ModelScene(name, [new ModelNode(name, -1, Matrix.Identity)], [new ModelPart(name, 0, [.. vertices], [.. indices], material, [], [])], [], []);
    }

    /// <summary>
    /// Finds the air that can be reached from around the block. The trees are hollow, and half of their faces look at a closed hole.
    /// </summary>
    private static OpenAir FindOpen(VoxelGrid grid)
    {
        var air = new OpenAir(grid.Width, grid.Height, grid.Depth);
        var queue = new Queue<(int X, int Y, int Z)>();
        Visit(-1, -1, -1);
        while (queue.TryDequeue(out var place))
        {
            foreach (var face in s_faces)
            {
                Visit(place.X + face.X, place.Y + face.Y, place.Z + face.Z);
            }
        }

        return air;

        void Visit(int x, int y, int z)
        {
            if (!grid.IsFull(x, y, z) && air.Add(x, y, z))
            {
                queue.Enqueue((x, y, z));
            }
        }
    }

    private static void AddFace(
        VoxelGrid grid, (int X, int Y, int Z) cube, (int X, int Y, int Z) face, Vector3 origin, List<ModelVertex> vertices, List<int> indices)
    {
        var normal = new Vector3(face.X, face.Y, face.Z);
        var side = face.Y != 0 ? (X: 1, Y: 0, Z: 0) : (X: 0, Y: 1, Z: 0);
        var other = face.X != 0 || face.Y != 0 ? (X: 0, Y: 0, Z: 1) : (X: 1, Y: 0, Z: 0);
        // makes the color linear, because the shader takes the one of a vertex as it is
        var color = grid[cube.X, cube.Y, cube.Z].ToVector3();
        color = new Vector3(MathF.Pow(color.X, 2.2f), MathF.Pow(color.Y, 2.2f), MathF.Pow(color.Z, 2.2f));
        var start = vertices.Count;
        Span<int> open = stackalloc int[4];
        for (var i = 0; i < 4; i++)
        {
            var (a, b) = (i is 1 or 2 ? 1 : -1, i > 1 ? 1 : -1);
            var first = IsFull(a, 0);
            var second = IsFull(0, b);
            open[i] = first && second ? 0 : 3 - (first ? 1 : 0) - (second ? 1 : 0) - (IsFull(a, b) ? 1 : 0);
            var middle = new Vector3(cube.X + 0.5f, cube.Y + 0.5f, cube.Z + 0.5f) - origin;
            var position = middle + ((normal + (new Vector3(side.X, side.Y, side.Z) * a) + (new Vector3(other.X, other.Y, other.Z) * b)) * 0.5f);
            vertices.Add(new ModelVertex(position, normal, new Color(color * s_corners[open[i]]), Vector2.Zero));
        }

        // cuts the square along its darkest line, or the shade of a corner would show a fold
        int[] order = open[0] + open[2] > open[1] + open[3] ? [1, 2, 3, 1, 3, 0] : [0, 1, 2, 0, 2, 3];
        indices.AddRange(order.Select(i => start + i));

        bool IsFull(int a, int b)
        {
            return grid.IsFull(
                cube.X + face.X + (side.X * a) + (other.X * b), cube.Y + face.Y + (side.Y * a) + (other.Y * b), cube.Z + face.Z + (side.Z * a) + (other.Z * b));
        }
    }
}

/// <summary>
/// Remembers which places around and inside a block are open, with a border of one cube on each side.
/// </summary>
internal sealed class OpenAir(int width, int height, int depth)
{
    private readonly bool[] _places = new bool[(width + 2) * (height + 2) * (depth + 2)];

    public bool Contains(int x, int y, int z) => GetIndex(x, y, z) is >= 0 and var index && _places[index];

    public bool Add(int x, int y, int z)
    {
        if (GetIndex(x, y, z) is not (>= 0 and var index) || _places[index])
        {
            return false;
        }

        _places[index] = true;
        return true;
    }

    private int GetIndex(int x, int y, int z)
    {
        return x < -1 || y < -1 || z < -1 || x > width || y > height || z > depth ? -1 : x + 1 + ((width + 2) * (y + 1 + ((height + 2) * (z + 1))));
    }
}

public readonly record struct Point3(int X, int Y, int Z);
