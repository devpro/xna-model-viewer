using System.Text;
using System.Text.RegularExpressions;
using AwesomeAssertions;
using ModelViewer.Drawing;
using Xunit;

namespace ModelViewer.UnitTests;

public partial class ShaderTest
{
    /// <summary>
    /// Finds a setting that the compiler dropped in OpenGL and not in the viewer.
    /// All the settings after it would then take the value of their neighbor, without any error.
    /// </summary>
    [Fact]
    public void Material_HasAsManySettingsInOpenGLAsInTheViewer()
    {
        using var stream = typeof(ModelRenderer).Assembly.GetManifestResourceStream("Material.mgfxo")!;
        using var reader = new BinaryReader(stream, Encoding.Latin1);
        // skips the mark, the version, the profile and the key of the file
        reader.ReadBytes(10);
        var buffers = new List<int>();
        for (var count = reader.ReadInt32(); count > 0; count--)
        {
            reader.ReadString();
            buffers.Add(reader.ReadUInt16() / 16);
            reader.ReadBytes(reader.ReadInt32() * (sizeof(int) + sizeof(ushort)));
        }

        var code = Encoding.Latin1.GetString(reader.ReadBytes((int)(stream.Length - stream.Position)));
        var arrays = SettingArray().Matches(code).Select(match => int.Parse(match.Groups[1].Value));

        buffers.Should().NotBeEmpty();
        arrays.Order().Should().Equal(buffers.Order());
    }

    [GeneratedRegex(@"uniform vec4 [pv]s_uniforms_vec4\[(\d+)\]")]
    private static partial Regex SettingArray();
}
