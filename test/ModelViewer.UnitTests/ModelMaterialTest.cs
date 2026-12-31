using AwesomeAssertions;
using Microsoft.Xna.Framework;
using ModelViewer.Loading;
using ModelViewer.Scene;
using Xunit;

namespace ModelViewer.UnitTests;

public sealed class ModelMaterialTest : IDisposable
{
    private readonly TemporaryFolder _folder = new();

    public void Dispose()
    {
        _folder.Dispose();
    }

    [Fact]
    public void Load_ReadsTheMaterialOfGltf()
    {
        _folder.Write("color.png");
        _folder.Write("surface.png");
        _folder.Write("relief.png");

        var material = LoadGltf("""
            "pbrMetallicRoughness": {
              "baseColorFactor": [0.5, 0.25, 1, 1], "metallicFactor": 0.75, "roughnessFactor": 0.25,
              "baseColorTexture": { "index": 0 }, "metallicRoughnessTexture": { "index": 1 }
            },
            "normalTexture": { "index": 2, "scale": 0.5 },
            "occlusionTexture": { "index": 1, "strength": 0.5 },
            "emissiveFactor": [0, 1, 0]
            """);

        material.Color.Should().Be(new Vector3(0.5f, 0.25f, 1), "glTF gives linear colors");
        (material.Metallic, material.Roughness).Should().Be((0.75f, 0.25f));
        (material.NormalScale, material.OcclusionStrength).Should().Be((0.5f, 0.5f));
        material.Emissive.Should().Be(new Vector3(0, 1, 0));
        material.BaseMap!.Name.Should().EndWith("color.png");
        material.MetalMap!.Name.Should().EndWith("surface.png");
        material.RoughMap.Should().BeSameAs(material.MetalMap, "an image is loaded once");
        material.OcclusionMap.Should().BeSameAs(material.MetalMap);
        material.NormalMap!.Name.Should().EndWith("relief.png");
        material.AlphaMode.Should().Be(AlphaMode.Opaque);
    }

    [Theory]
    [InlineData("\"baseColorTexture\": { \"index\": 0, \"texCoord\": -1 }")]
    [InlineData("\"baseColorTexture\": {\"index\":0,\"texCoord\":-1}")]
    public void Load_ReadsAnImageWithoutCoordinates(string image)
    {
        _folder.Write("color.png");

        var material = LoadGltf($"\"pbrMetallicRoughness\": {{ {image} }}");

        material.BaseMap!.Name.Should().EndWith("color.png", "Blender writes -1 for a surface that has no coordinates");
    }

    [Theory]
    [InlineData("\"alphaMode\": \"MASK\", \"alphaCutoff\": 0.25", AlphaMode.Cutout, 0.25f)]
    [InlineData("\"alphaMode\": \"BLEND\"", AlphaMode.Blend, 0.5f)]
    [InlineData("\"name\": \"plain\"", AlphaMode.Opaque, 0.5f)]
    public void Load_ReadsTheTransparencyOfGltf(string json, AlphaMode mode, float cutoff)
    {
        var material = LoadGltf(json);

        (material.AlphaMode, material.AlphaCutoff).Should().Be((mode, cutoff));
    }

    [Theory]
    [InlineData("my%20color.png", "my color.png")]
    [InlineData("my%20color.png", "my%20color.png")]
    [InlineData("100%.png", "100%.png")]
    public void Load_FindsAnImageOfGltfWithASpaceInItsName(string uri, string file)
    {
        _folder.Write(file);
        var path = _folder.Write("space.gltf", $$"""
            {
              "asset": { "version": "2.0" }, "scene": 0, "scenes": [{ "nodes": [0] }], "nodes": [{ "mesh": 0 }],
              "meshes": [{ "primitives": [{ "attributes": { "POSITION": 0 }, "material": 0 }] }],
              "buffers": [{ "byteLength": 36, "uri": "data:application/octet-stream;base64,AAAAAAAAAAAAAAAAAACAPwAAAAAAAAAAAAAAAAAAgD8AAAAA" }],
              "bufferViews": [{ "buffer": 0, "byteLength": 36 }],
              "accessors": [{ "bufferView": 0, "componentType": 5126, "count": 3, "type": "VEC3", "min": [0, 0, 0], "max": [1, 1, 0] }],
              "images": [{ "uri": "{{uri}}" }], "textures": [{ "source": 0 }],
              "materials": [{ "pbrMetallicRoughness": { "baseColorTexture": { "index": 0 } } }]
            }
            """);

        var scene = ModelImporter.Load(path);

        scene.Warnings.Should().BeEmpty();
        scene.Parts[0].Material.BaseMap!.Name.Should().EndWith(file);
    }

    [Theory]
    [InlineData("\"name\": \"shell\"", true)]
    [InlineData("\"doubleSided\": true", false)]
    public void Load_ReadsTheSidesOfGltf(string json, bool isSingleSided)
    {
        LoadGltf(json).IsSingleSided.Should().Be(isSingleSided);
    }

    [Fact]
    public void Load_ShowsBothSidesOfTheOtherFormats()
    {
        var path = _folder.Write("plain.obj", "v 0 0 0\nv 1 0 0\nv 0 1 0\nf 1 2 3\n");

        ModelImporter.Load(path).Parts[0].Material.IsSingleSided.Should().BeFalse();
    }

    [Fact]
    public void Load_ReadsTheSecondSetOfCoordinates()
    {
        _folder.Write("color.png");
        _folder.Write("relief.png");

        var material = LoadGltf("""
            "pbrMetallicRoughness": { "baseColorTexture": { "index": 0 } },
            "normalTexture": { "index": 2, "texCoord": 1 }
            """);

        material.Placements.Where(pair => pair.Value.IsSecond).Select(pair => pair.Key).Should().Equal(MaterialMap.Normal);
    }

    [Theory]
    [InlineData(0.25f, 0.5f, 0, 1, 1)]
    [InlineData(0, 0, 0, 3, 2)]
    [InlineData(0.7f, 0.3f, 1.2f, 0.5f, 0.5f)]
    [InlineData(-0.4f, 1.5f, -0.6f, 2, 5)]
    public void Load_MovesTheTexturesAsGltfAsks(float x, float y, float angle, float width, float height)
    {
        _folder.Write("color.png");

        var placement = LoadGltf(FormattableString.Invariant($$"""
            "pbrMetallicRoughness": { "baseColorTexture": { "index": 0, "extensions": { "KHR_texture_transform": {
              "offset": [{{x}}, {{y}}], "rotation": {{angle}}, "scale": [{{width}}, {{height}}] } } } }
            """)).GetPlacement(MaterialMap.Base);

        // follows the order of the specification: scale, then turn, then move
        var scaled = new Vector2(0.3f * width, 0.8f * height);
        var (sin, cos) = MathF.SinCos(angle);
        var expected = new Vector2((cos * scaled.X) + (sin * scaled.Y) + x, (cos * scaled.Y) - (sin * scaled.X) + y);
        Vector2.Distance(placement.Apply(new Vector2(0.3f, 0.8f)), expected).Should().BeLessThan(0.0001f);
    }

    [Fact]
    public void Load_ReadsTheVarnish()
    {
        _folder.Write("color.png");
        _folder.Write("surface.png");
        _folder.Write("relief.png");

        var material = LoadGltf("""
            "extensions": { "KHR_materials_clearcoat": {
              "clearcoatFactor": 0.75, "clearcoatTexture": { "index": 0 },
              "clearcoatRoughnessFactor": 0.25, "clearcoatRoughnessTexture": { "index": 1, "texCoord": 1 },
              "clearcoatNormalTexture": { "index": 2, "scale": 0.5 } } }
            """);

        (material.Coat, material.CoatRoughness, material.CoatNormalScale).Should().Be((0.75f, 0.25f, 0.5f));
        new[] { material.CoatMap, material.CoatRoughMap, material.CoatNormalMap }.Select(image => Path.GetFileName(image!.Name))
            .Should().Equal("color.png", "surface.png", "relief.png");
        material.GetPlacement(MaterialMap.CoatRough).IsSecond.Should().BeTrue();
        LoadGltf("\"name\": \"plain\"").Coat.Should().Be(0);
    }

    [Fact]
    public void Load_ReadsTheFibersOfAFabric()
    {
        _folder.Write("color.png");
        _folder.Write("surface.png");

        var material = LoadGltf("""
            "extensions": { "KHR_materials_sheen": {
              "sheenColorFactor": [1, 0.5, 0.25], "sheenColorTexture": { "index": 0 },
              "sheenRoughnessFactor": 0.75, "sheenRoughnessTexture": { "index": 1, "texCoord": 1 } } }
            """);

        (material.Sheen, material.SheenRoughness).Should().Be((new Vector3(1, 0.5f, 0.25f), 0.75f));
        new[] { material.SheenColorMap, material.SheenRoughMap }.Select(image => Path.GetFileName(image!.Name)).Should().Equal("color.png", "surface.png");
        material.GetPlacement(MaterialMap.SheenRough).IsSecond.Should().BeTrue();
        LoadGltf("\"name\": \"plain\"").Sheen.Should().Be(Vector3.Zero);
    }

    [Fact]
    public void Load_ReadsAThinFilm()
    {
        _folder.Write("color.png");
        _folder.Write("surface.png");

        var material = LoadGltf("""
            "extensions": { "KHR_materials_iridescence": {
              "iridescenceFactor": 0.75, "iridescenceTexture": { "index": 0 }, "iridescenceIor": 1.5, "iridescenceThicknessMinimum": 200,
              "iridescenceThicknessTexture": { "index": 1, "texCoord": 1, "extensions": { "KHR_texture_transform": { "scale": [2, 4] } } } } }
            """);

        (material.Film, material.FilmIor, material.ThinnestFilm, material.ThickestFilm).Should().Be((0.75f, 1.5f, 200, 400));
        new[] { material.FilmMap, material.FilmThicknessMap }.Select(image => Path.GetFileName(image!.Name)).Should().Equal("color.png", "surface.png");
        material.GetPlacement(MaterialMap.FilmThickness).Should().Be(MapPlacement.Create(true, Vector2.Zero, 0, new Vector2(2, 4)));
        LoadGltf("\"name\": \"plain\"").Film.Should().Be(0);
    }

    [Fact]
    public void Load_PutsAThinFilmOnItsMaterial_WhenTheNamesAreTheSame()
    {
        // gives the roughness of each material the value of its film, to tell which one it is
        var materials = string.Join(", ", new[] { "0.25", "0.5", "0.75" }.Select(value => $$"""
            { "name": "bubble", "pbrMetallicRoughness": { "roughnessFactor": {{value}} }, "extensions": { "KHR_materials_iridescence": { "iridescenceFactor": {{value}} } } }
            """));
        var positions = Convert.ToBase64String([.. new float[] { 0, 0, 0, 1, 0, 0, 0, 1, 0 }.SelectMany(BitConverter.GetBytes)]);
        var path = _folder.Write("bubbles.gltf", $$"""
            {
              "asset": { "version": "2.0" }, "extensionsUsed": ["KHR_materials_iridescence"],
              "scene": 0, "scenes": [{ "nodes": [0] }], "nodes": [{ "mesh": 0, "children": [1] }, { "mesh": 1 }],
              "meshes": [
                { "primitives": [{ "attributes": { "POSITION": 0 }, "material": 2 }] },
                { "primitives": [{ "attributes": { "POSITION": 0 }, "material": 0 }] }
              ],
              "buffers": [{ "byteLength": 36, "uri": "data:application/octet-stream;base64,{{positions}}" }],
              "bufferViews": [{ "buffer": 0, "byteLength": 36 }],
              "accessors": [{ "bufferView": 0, "componentType": 5126, "count": 3, "type": "VEC3", "min": [0, 0, 0], "max": [1, 1, 0] }],
              "materials": [{{materials}}]
            }
            """);

        var parts = ModelImporter.Load(path).Parts;

        parts.Select(part => part.Material.Roughness).Should().BeEquivalentTo([0.25f, 0.75f]);
        parts.Should().OnlyContain(part => part.Material.Film == part.Material.Roughness);
    }

    [Fact]
    public void Load_KeepsGlassThatIsCutOut()
    {
        var material = LoadGltf("""
            "alphaMode": "MASK", "extensions": { "KHR_materials_transmission": { "transmissionFactor": 1 } }
            """);

        material.AlphaMode.Should().Be(AlphaMode.Cutout);
        material.Opacity.Should().BeGreaterThan(material.AlphaCutoff, "the whole glass would be cut");
    }

    [Fact]
    public void Load_ReadsGlass()
    {
        _folder.Write("color.png");
        _folder.Write("surface.png");

        var material = LoadGltf("""
            "extensions": {
              "KHR_materials_transmission": { "transmissionFactor": 0.75, "transmissionTexture": { "index": 0 } },
              "KHR_materials_volume": { "thicknessFactor": 2, "thicknessTexture": { "index": 1 }, "attenuationDistance": 0.5, "attenuationColor": [1, 0.5, 0] },
              "KHR_materials_ior": { "ior": 1.25 }, "KHR_materials_dispersion": { "dispersion": 3 }
            }
            """);

        (material.Transmission, material.Thickness, material.Ior, material.Dispersion).Should().Be((0.75f, 2, 1.25f, 3));
        new[] { material.TransmissionMap, material.ThicknessMap }.Select(image => Path.GetFileName(image!.Name)).Should().Equal("color.png", "surface.png");
        // keeps half of the green after half a unit, and nearly no blue
        material.Absorption.X.Should().Be(0);
        MathF.Exp(-material.Absorption.Y * 0.5f).Should().BeApproximately(0.5f, 0.001f);
        material.Absorption.Z.Should().BePositive().And.BeLessThan(100);
        LoadGltf("\"name\": \"plain\"").Should().Match<ModelMaterial>(plain => plain.Transmission == 0 && plain.Ior == 1.5f && plain.Absorption == Vector3.Zero);
    }

    [Fact]
    public void Load_ReadsTheReflections()
    {
        _folder.Write("color.png");
        _folder.Write("surface.png");

        var material = LoadGltf("""
            "extensions": { "KHR_materials_specular": {
              "specularFactor": 0.5, "specularTexture": { "index": 0 }, "specularColorFactor": [10, 1, 0.5], "specularColorTexture": { "index": 1 } } }
            """);

        (material.Specular, material.SpecularColor).Should().Be((0.5f, new Vector3(10, 1, 0.5f)));
        new[] { material.SpecularMap, material.SpecularColorMap }.Select(image => Path.GetFileName(image!.Name)).Should().Equal("color.png", "surface.png");
    }

    [Fact]
    public void Load_ReadsAColorOfReflectionsWithAGloss()
    {
        _folder.Write("color.png");
        _folder.Write("surface.png");

        // has a plain version too, for the programs that do not know the other one
        var material = LoadGltf("""
            "pbrMetallicRoughness": { "baseColorFactor": [1, 0, 0, 1], "baseColorTexture": { "index": 2 } },
            "extensions": { "KHR_materials_pbrSpecularGlossiness": {
              "diffuseFactor": [0.5, 0.25, 1, 0.75], "diffuseTexture": { "index": 0 }, "specularFactor": [0.1, 0.2, 0.3], "glossinessFactor": 0.5,
              "specularGlossinessTexture": { "index": 1, "extensions": { "KHR_texture_transform": { "offset": [0.25, 0] } } } } }
            """);

        (material.Color, material.Opacity, material.Metallic).Should().Be((new Vector3(0.5f, 0.25f, 1), 0.75f, 0));
        // reflects the color as it is, because the bend of the light gives nothing more to it
        MathF.Pow((material.Ior - 1) / (material.Ior + 1), 2).Should().Be(1);
        (material.Specular, material.SpecularColor).Should().Be((1, new Vector3(0.1f, 0.2f, 0.3f)));
        new[] { material.BaseMap, material.SpecularColorMap, material.RoughMap }.Select(image => Path.GetFileName(image!.Name))
            .Should().Equal("color.png", "surface.png", "surface.png");
        (material.MetalMap, material.Roughness, material.RoughMap!.Gloss).Should().Be((null, 1, 0.5f));
        material.SpecularColorMap!.Gloss.Should().BeNull();
        material.GetPlacement(MaterialMap.Rough).Move.Should().Be(new Vector2(0.25f, 0));
        material.GetPlacement(MaterialMap.SpecularColor).Move.Should().Be(new Vector2(0.25f, 0));
    }

    [Theory]
    [InlineData("", 1, 0)]
    [InlineData("\"specularFactor\": [0, 0, 0], \"glossinessFactor\": 0.25", 0, 0.75f)]
    public void Load_ReadsAGlossWithoutAnImage(string values, float specular, float roughness)
    {
        var material = LoadGltf($$"""
            "extensions": { "KHR_materials_pbrSpecularGlossiness": { {{values}} } }
            """);

        (material.Color, material.SpecularColor, material.Metallic, material.Roughness).Should().Be((Vector3.One, new Vector3(specular), 0, roughness));
        (material.RoughMap, material.SpecularColorMap).Should().Be((null, null));
    }

    [Theory]
    [InlineData("\"KHR_materials_retroreflection\": { \"retroreflectionFactor\": 1 }", "*retroreflection*")]
    [InlineData("\"KHR_materials_transmission\": { \"transmissionFactor\": 1 }, \"KHR_materials_specular\": { \"specularTexture\": { \"index\": 0 } }", "*image of the reflections*")]
    public void Load_TellsWhichLayersAreNotShown(string extensions, string warning)
    {
        _folder.Write("color.png");

        LoadGltfScene($"\"extensions\": {{ {extensions} }}").Warnings.Should().ContainSingle().Which.Should().Match(warning);
    }

    [Fact]
    public void Load_ReadsWhatScattersInside()
    {
        _folder.Write("color.png");
        _folder.Write("surface.png");

        var material = LoadGltf("""
            "extensions": { "KHR_materials_transmission": { "transmissionFactor": 1 }, "KHR_materials_scatter": {
              "scatterStrengthFactor": 0.5, "scatterStrengthTexture": { "index": 0 }, "scatterAnisotropy": 1,
              "multiscatterColorFactor": [0.25, 1, 0.5], "multiscatterColorTexture": { "index": 1 } } }
            """);

        (material.Scatter, material.ScatterColor).Should().Be((0.5f, new Vector3(0.25f, 1, 0.5f)));
        material.ScatterDirection.Should().BeInRange(0.99f, 0.9999f, "the formula divides by zero at 1");
        new[] { material.ScatterMap, material.ScatterColorMap }.Select(image => Path.GetFileName(image!.Name)).Should().Equal("color.png", "surface.png");
    }

    [Theory]
    [InlineData(0, 0, false)]
    [InlineData(1, 0, true)]
    [InlineData(1, 2, false)]
    public void IsScattering_NeedsSomethingInside(float transmission, float thickness, bool isScattering)
    {
        var material = new ModelMaterial("skin") { Scatter = 1, Transmission = transmission, Thickness = thickness };

        material.IsScattering.Should().Be(isScattering);
        (material with { Transmission = 1, GlassColor = new Vector3(0.5f), GlassDistance = 1 }).IsScattering.Should().BeTrue();
    }

    [Fact]
    public void Load_ReadsALeaf()
    {
        _folder.Write("color.png");
        _folder.Write("surface.png");

        var material = LoadGltf("""
            "extensions": { "KHR_materials_diffuse_transmission": {
              "diffuseTransmissionFactor": 0.5, "diffuseTransmissionTexture": { "index": 0 },
              "diffuseTransmissionColorFactor": [0.25, 1, 0.5], "diffuseTransmissionColorTexture": { "index": 1 } } }
            """);

        (material.Leaf, material.LeafColor).Should().Be((0.5f, new Vector3(0.25f, 1, 0.5f)));
        new[] { material.LeafMap, material.LeafColorMap }.Select(image => Path.GetFileName(image!.Name)).Should().Equal("color.png", "surface.png");
    }

    [Fact]
    public void Load_ReadsABrushedMetal()
    {
        _folder.Write("surface.png");

        var material = LoadGltf("""
            "extensions": { "KHR_materials_anisotropy": { "anisotropyStrength": 0.5, "anisotropyRotation": 1.5, "anisotropyTexture": { "index": 1 } } }
            """);

        (material.Anisotropy, material.AnisotropyRotation).Should().Be((0.5f, 1.5f));
        Path.GetFileName(material.AnisotropyMap!.Name).Should().Be("surface.png");
    }

    [Fact]
    public void Load_TurnsOffALight_WhoseImageIsMissing()
    {
        var material = LoadGltf("\"emissiveFactor\": [1, 1, 1], \"emissiveTexture\": { \"index\": 0 }");

        material.Emissive.Should().Be(Vector3.Zero);
    }

    [Fact]
    public void Load_ReadsAMaterialWithoutLight()
    {
        LoadGltf("\"extensions\": { \"KHR_materials_unlit\": {} }").IsUnlit.Should().BeTrue();
        LoadGltf("\"name\": \"plain\"").IsUnlit.Should().BeFalse();
    }

    [Theory]
    [InlineData("Kd 0.5 0.5 0.5\nmap_Kd leaf.png", AlphaMode.Unknown, false)]
    [InlineData("map_Kd leaf.png\nmap_d leaf.png", AlphaMode.Cutout, false)]
    [InlineData("map_Kd leaf.png\nmap_d shape.png", AlphaMode.Cutout, true)]
    [InlineData("Kd 1 1 1\nd 0.5", AlphaMode.Blend, false)]
    [InlineData("Kd 1 1 1", AlphaMode.Opaque, false)]
    public void Load_ReadsTheTransparencyOfObj(string lines, AlphaMode mode, bool hasOpacityMap)
    {
        _folder.Write("leaf.png");
        _folder.Write("shape.png");
        _folder.Write("leaf.mtl", $"newmtl leaf\n{lines}\n");

        var material = ModelImporter.Load(_folder.Write("tree.obj", "mtllib leaf.mtl\nusemtl leaf\nv 0 0 0\nv 1 0 0\nv 0 1 0\nf 1 2 3\n")).Parts[0].Material;

        material.AlphaMode.Should().Be(mode);
        (material.OpacityMap is not null).Should().Be(hasOpacityMap);
        (material.Metallic, material.Roughness).Should().Be((0, ModelMaterial.DefaultRoughness));
    }

    [Fact]
    public void Load_MakesTheColorsOfOldFormatsLinear()
    {
        _folder.Write("gray.mtl", "newmtl gray\nKd 0.5 0.5 0.5\n");

        var scene = ModelImporter.Load(_folder.Write("gray.obj", "mtllib gray.mtl\nusemtl gray\nv 0 0 0\nv 1 0 0\nv 0 1 0\nf 1 2 3\n"));

        scene.Parts[0].Material.Color.X.Should().BeApproximately(0.218f, 0.001f);
    }

    private ModelMaterial LoadGltf(string material)
    {
        return LoadGltfScene(material).Parts[0].Material;
    }

    private ModelScene LoadGltfScene(string material)
    {
        var positions = Convert.ToBase64String([.. new float[] { 0, 0, 0, 1, 0, 0, 0, 1, 0 }.SelectMany(BitConverter.GetBytes)]);
        var path = _folder.Write("model.gltf", $$"""
            {
              "asset": { "version": "2.0" },
              "extensionsUsed": ["KHR_materials_unlit", "KHR_materials_transmission", "KHR_materials_clearcoat", "KHR_materials_sheen", "KHR_materials_iridescence", "KHR_materials_volume", "KHR_materials_ior", "KHR_materials_dispersion",
                "KHR_materials_anisotropy", "KHR_materials_diffuse_transmission", "KHR_materials_scatter", "KHR_materials_specular", "KHR_materials_retroreflection", "KHR_texture_transform",
                "KHR_materials_pbrSpecularGlossiness"],
              "scene": 0, "scenes": [{ "nodes": [0] }], "nodes": [{ "mesh": 0 }],
              "meshes": [{ "primitives": [{ "attributes": { "POSITION": 0 }, "material": 0 }] }],
              "buffers": [{ "byteLength": 36, "uri": "data:application/octet-stream;base64,{{positions}}" }],
              "bufferViews": [{ "buffer": 0, "byteLength": 36 }],
              "accessors": [{ "bufferView": 0, "componentType": 5126, "count": 3, "type": "VEC3", "min": [0, 0, 0], "max": [1, 1, 0] }],
              "images": [{ "uri": "color.png" }, { "uri": "surface.png" }, { "uri": "relief.png" }],
              "textures": [{ "source": 0 }, { "source": 1 }, { "source": 2 }],
              "materials": [{ {{material}} }]
            }
            """);
        return ModelImporter.Load(path);
    }
}
