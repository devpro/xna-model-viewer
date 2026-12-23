using AwesomeAssertions;
using ModelViewer.Loading;
using Xunit;

namespace ModelViewer.UnitTests;

public sealed class ModelLibraryTest : IDisposable
{
    private readonly TemporaryFolder _folder = new();

    public void Dispose()
    {
        _folder.Dispose();
    }

    [Fact]
    public void Move_GoesThroughTheModels_AndComesBack()
    {
        _folder.Write("b.glb");
        _folder.Write("a.FBX");
        _folder.Write("c.x");
        _folder.Write("notes.txt");

        var models = ModelLibrary.Open(Path.Combine(_folder.Path, "b.glb"));

        (models.FileIndex, models.Pack!.Files.Count).Should().Be((1, 3));
        models.Move(1);
        models.Current.Should().EndWith("c.x");
        models.Move(1);
        models.Current.Should().EndWith("a.FBX");
        models.Move(-1);
        models.Current.Should().EndWith("c.x");
    }

    [Fact]
    public void Move_GoesOnInTheNextPack()
    {
        _folder.Write("a/1.glb");
        _folder.Write("b/2.glb");
        _folder.Write("b/3.glb");
        var library = ModelLibrary.Open(_folder.Path);

        library.Move(1);
        library.Current.Should().EndWith("2.glb");
        library.Move(-1);
        library.Current.Should().EndWith("1.glb");
        library.Move(-1);
        library.Current.Should().EndWith("3.glb");
        library.Move(1);
        library.Current.Should().EndWith("1.glb");
    }

    [Fact]
    public void SetFilter_SearchesEveryPack()
    {
        _folder.Write("Dungeon/sword_shield.glb");
        _folder.Write("Dungeon/barrel.glb");
        _folder.Write("Knights/Sword_Long.glb");
        _folder.Write("Knights/helmet.glb");
        var library = ModelLibrary.Open(_folder.Path);
        library.MovePack(1);
        library.Move(1);
        library.Current.Should().EndWith("Sword_Long.glb");

        library.SetFilter("SWORD");
        library.Packs.Select(pack => pack.Files.Count).Should().Equal(1, 1);
        library.Current.Should().EndWith("Sword_Long.glb", "the selected model still matches");

        library.SetFilter("sword dungeon");
        library.Current.Should().EndWith("sword_shield.glb", "the name of the pack counts too");

        library.SetFilter("dragon");
        library.Current.Should().BeNull();
        library.IsEmpty.Should().BeFalse();
        library.Move(1);
        library.MovePack(1);

        library.SetFilter("");
        library.Packs.Sum(pack => pack.Files.Count).Should().Be(4);
        library.Current.Should().EndWith("sword_shield.glb", "a filter without result does not lose the model");
    }

    [Fact]
    public void OpenDefault_FindsTheLibraryAboveTheProgram()
    {
        _folder.Write("repository/.git/HEAD");
        _folder.Write("repository/library/Robots/arms/left.glb");
        _folder.Write("repository/library/.Cars.download/car.glb");
        _folder.Write("repository/library/Empty/notes.txt");
        _folder.Write("repository/bin/Models/ship.fbx");

        var library = ModelLibrary.OpenDefault(Path.Combine(_folder.Path, "repository", "bin"));

        library.Packs.Select(pack => pack.Name).Should().Equal("Examples", "Robots");
        library.MovePack(-1);
        library.Current.Should().EndWith("left.glb");
        library.MovePack(1);
        library.Current.Should().EndWith("ship.fbx");
    }

    [Fact]
    public void OpenDefault_StaysInTheRepository()
    {
        _folder.Write("library/Private/secret.glb");
        _folder.Write("repository/.git/HEAD");
        _folder.Write("repository/bin/Models/ship.fbx");

        var library = ModelLibrary.OpenDefault(Path.Combine(_folder.Path, "repository", "bin"));

        library.Packs.Should().ContainSingle().Which.Name.Should().Be("Examples");
        library.IsLibraryMissing.Should().BeTrue();
    }

    [Fact]
    public void Open_KeepsAFileThatDoesNotExist()
    {
        ModelLibrary.Open(Path.Combine(_folder.Path, "lost.fbx")).Current.Should().EndWith("lost.fbx");
    }

    [Fact]
    public void Move_DoesNothing_InAnEmptyFolder()
    {
        var models = ModelLibrary.Open(_folder.Path);

        models.Move(1);

        models.Current.Should().BeNull();
    }
}
