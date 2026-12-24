using AwesomeAssertions;
using ModelViewer.Drawing;
using ModelViewer.Loading;
using ModelViewer.Scene;
using Xunit;

namespace ModelViewer.UnitTests;

public class Ktx2ReaderTest
{
    // are the same image of 8 x 8 pixels in the two forms: red and green above, blue and a clear gray below
    // come from the encoder of Khronos, so that the reader is not checked against its own errors
    private const string Small =
        "q0tUWCAyMLsNChoKAAAAAAEAAAAIAAAACAAAAAAAAAAAAAAAAQAAAAEAAAABAAAAaAAAADwAAACkAAAAQAAAAOgAAAAAAAAAoQAAAAAAAACJAQAAAAAAAAQA"
        + "AAAAAAAAAAAAAAAAAAA8AAAAAAAAAAIAOACjAQIAAwMAAAgIAAAAAAAAAAA/AAAAAAAAAAAA/////0AAPw8AAAAAAAAAAP////86AAAAS1RYd3JpdGVyAFVu"
        + "aWRlbnRpZmllZCBhcHAgLyBsaWJrdHggZXhpdGNvZGUtMTI4LU5PVEZPVU5EAAAAAAAAAAcABAA6AAAAEQAAAC4AAAAAAAAAAAAAAAAAAAACAAAAAgAAAAIA"
        + "AAAgQBQAAQAAQBCdZiP8agBxAAIAAIBB9+yMiAKYGBAAAAAMwx6YCUUApgAAAAAAAaAYMLXbnK05BK8AVFVVVSUnJyevqqqqAgAAAAAAwUQAAAAAAADy3ytA"
        + "ATABQAAAAAACuRQBEQMGAAAAIUtOEwBMAAAAAAAAIIAAO2EOAA==";

    private const string Detailed =
        "q0tUWCAyMLsNChoKAAAAAAEAAAAIAAAACAAAAAAAAAAAAAAAAQAAAAEAAAACAAAAaAAAACwAAACUAAAAQAAAAAAAAAAAAAAAAAAAAAAAAADUAAAAAAAAADkA"
        + "AAAAAAAAQAAAAAAAAAAsAAAAAAAAAAIAKACmAQIAAwMAABAAAAAAAAAAAAB/AwAAAAAAAAAA/////zoAAABLVFh3cml0ZXIAVW5pZGVudGlmaWVkIGFwcCAv"
        + "IGxpYmt0eCBleGl0Y29kZS0xMjgtTk9URk9VTkQAAAAotS/9IECFAQBUAhcZBeU/yMYAFwUZ5T8w2QUZMDAmAwDowHp6SUjAVdlR2VHZUdkDAICUmcYQgAs=";

    [Theory]
    [InlineData(Small, new byte[] { 198, 41, 41, 255 }, new byte[] { 43, 200, 43, 255 }, new byte[] { 40, 40, 197, 128 }, new byte[] { 173, 107, 107, 64 })]
    [InlineData(Detailed, new byte[] { 200, 40, 40, 255 }, new byte[] { 40, 200, 40, 255 }, new byte[] { 40, 40, 200, 128 }, new byte[] { 212, 100, 100, 64 })]
    public void Decode_ReadsBothForms(string file, byte[] topLeft, byte[] topRight, byte[] bottomLeft, byte[] bottomRight)
    {
        var image = TextureLoader.Decode(new ModelImage("color.ktx2", Convert.FromBase64String(file)));

        (image.Width, image.Height).Should().Be((8, 8));
        // are the exact values of the decoder of Khronos
        image.Pixels[..4].Should().Equal(topLeft);
        image.Pixels[28..32].Should().Equal(topRight);
        image.Pixels[224..228].Should().Equal(bottomLeft);
        image.Pixels[252..].Should().Equal(bottomRight);
    }

    [Theory]
    [InlineData(Small)]
    [InlineData(Detailed)]
    public void Read_ExplainsAFileThatIsCut(string text)
    {
        var file = Convert.FromBase64String(text);

        for (var size = 12; size < file.Length; size += 7)
        {
            var cut = file[..size];
            FluentActions.Invoking(() => Ktx2Reader.Read(cut)).Should().Throw<InvalidDataException>().WithMessage("*KTX2*");
        }
    }

    [Fact]
    public void Read_NamesAFormatThatIsNotRead()
    {
        var file = Convert.FromBase64String(Detailed);
        file[BitConverter.ToInt32(file, 48) + 12] = 134;

        FluentActions.Invoking(() => Ktx2Reader.Read(file)).Should().Throw<NotSupportedException>().WithMessage("*134*");
    }

    [Fact]
    public void Load_FindsAnImageThatOnlyTheExtensionNames()
    {
        using var folder = new TemporaryFolder();
        File.WriteAllBytes(folder.Write("color.ktx2"), Convert.FromBase64String(Small));
        var path = folder.Write("model.gltf", """
            {
              "asset": { "version": "2.0" }, "extensionsUsed": ["KHR_texture_basisu"], "extensionsRequired": ["KHR_texture_basisu"],
              "scene": 0, "scenes": [{ "nodes": [0] }], "nodes": [{ "mesh": 0 }],
              "meshes": [{ "primitives": [{ "attributes": { "POSITION": 0 }, "material": 0 }] }],
              "buffers": [{ "byteLength": 36, "uri": "data:application/octet-stream;base64,AAAAAAAAAAAAAAAAAACAPwAAAAAAAAAAAAAAAAAAgD8AAAAA" }],
              "bufferViews": [{ "buffer": 0, "byteLength": 36 }],
              "accessors": [{ "bufferView": 0, "componentType": 5126, "count": 3, "type": "VEC3", "min": [0, 0, 0], "max": [1, 1, 0] }],
              "images": [{ "uri": "color.ktx2" }], "textures": [{ "extensions": { "KHR_texture_basisu": { "source": 0 } } }],
              "materials": [{
                "pbrMetallicRoughness": { "baseColorTexture": { "index": 0 } },
                "extensions": { "KHR_materials_sheen": { "sheenColorFactor": [1, 1, 1], "sheenColorTexture": { "index": 0 } } }
              }]
            }
            """);

        var scene = ModelImporter.Load(path);

        scene.Warnings.Should().BeEmpty();
        scene.Parts.Should().ContainSingle().Subject.Material.BaseMap!.Name.Should().EndWith("color.ktx2");
    }
}
