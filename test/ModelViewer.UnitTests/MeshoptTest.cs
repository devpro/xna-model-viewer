using System.Runtime.InteropServices;
using AwesomeAssertions;
using ModelViewer.Loading;
using Xunit;

namespace ModelViewer.UnitTests;

public class MeshoptTest
{
    // comes from the tests of meshoptimizer: Copyright (C) 2016-2026 Arseny Kapoulkine, MIT License
    private static readonly byte[] s_triangles = Convert.FromHexString("E1F010FE1F3D000A007687566778A9866589689801690000");

    [Fact]
    public void Decode_ReadsTriangles()
    {
        var result = Meshopt.Decode(s_triangles, 15, 4, "TRIANGLES", "NONE");

        MemoryMarshal.Cast<byte, uint>(result).ToArray().Should().Equal(0, 1, 2, 2, 1, 3, 0, 1, 2, 2, 1, 5, 2, 1, 4);
    }

    [Theory]
    [InlineData("TRIANGLES")]
    [InlineData("INDICES")]
    [InlineData("ATTRIBUTES")]
    public void Decode_ExplainsDamagedData(string mode)
    {
        foreach (var size in new[] { 0, 1, 5, 12 })
        {
            var cut = s_triangles[..size];
            FluentActions.Invoking(() => Meshopt.Decode(cut, 15, 4, mode, "NONE")).Should().Throw<InvalidDataException>();
        }
    }
}
