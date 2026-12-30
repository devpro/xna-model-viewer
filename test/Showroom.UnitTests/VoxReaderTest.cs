using AwesomeAssertions;
using Microsoft.Xna.Framework;
using ModelViewer.Loading;
using ModelViewer.Scene;
using Showroom.Loading;
using Xunit;

namespace Showroom.UnitTests;

public class VoxReaderTest
{
    [Fact]
    public void Read_turns_the_top_of_the_file_up()
    {
        var grid = VoxReader.Read(CreateFile(2, 3, 4, (1, 0, 3, 2)));

        (grid.Width, grid.Height, grid.Depth).Should().Be((2, 4, 3));
        grid.IsFull(1, 3, 2).Should().BeTrue();
        // is the second color, because the number zero means that there is no cube
        grid[1, 3, 2].R.Should().Be(1);
    }

    [Fact]
    public void Read_leaves_out_a_cube_that_is_outside_of_the_block()
    {
        var grid = VoxReader.Read(CreateFile(2, 2, 2, (200, 200, 200, 1), (0, 0, 0, 1)));

        Count(VoxReader.Build("block", grid, new ModelMaterial("m"))).Should().Be(5 * 2);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-5)]
    [InlineData(100_000)]
    public void Read_refuses_a_wrong_size(int size)
    {
        var read = () => VoxReader.Read(CreateFile(size, 2, 2, (0, 0, 0, 1)));

        read.Should().Throw<ModelLoadException>();
    }

    [Fact]
    public void Build_leaves_out_the_bottom_and_the_faces_between_two_cubes()
    {
        var grid = new VoxelGrid(2, 1, 1) { [0, 0, 0] = Color.Red, [1, 0, 0] = Color.Red };

        Count(VoxReader.Build("pair", grid, new ModelMaterial("m"))).Should().Be(8 * 2);
    }

    [Fact]
    public void Build_leaves_out_a_hole_that_nothing_opens()
    {
        var grid = new VoxelGrid(3, 3, 3);
        for (var i = 0; i < 27; i++)
        {
            grid[i % 3, i / 3 % 3, i / 9] = i == 13 ? default : Color.Red;
        }

        // has five sides of nine squares, and none of the six around the hole
        Count(VoxReader.Build("box", grid, new ModelMaterial("m"))).Should().Be(5 * 9 * 2);
    }

    private static int Count(ModelScene model) => model.Parts[0].Indices.Length / 3;

    private static byte[] CreateFile(int x, int y, int z, params (int X, int Y, int Z, int Number)[] cubes)
    {
        using var stream = new MemoryStream();
        using var writer = new BinaryWriter(stream);
        writer.Write("VOX "u8);
        writer.Write(150);
        Write("MAIN", []);
        Write("SIZE", [.. BitConverter.GetBytes(x), .. BitConverter.GetBytes(y), .. BitConverter.GetBytes(z)]);
        Write("XYZI", [.. BitConverter.GetBytes(cubes.Length), .. cubes.SelectMany(cube => new[] { (byte)cube.X, (byte)cube.Y, (byte)cube.Z, (byte)cube.Number })]);
        Write("RGBA", [.. Enumerable.Range(0, 256).SelectMany(i => new byte[] { (byte)i, 0, 0, 255 })]);
        return stream.ToArray();

        void Write(string name, byte[] data)
        {
            writer.Write(System.Text.Encoding.ASCII.GetBytes(name));
            writer.Write(data.Length);
            writer.Write(0);
            writer.Write(data);
        }
    }
}
