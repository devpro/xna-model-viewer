using AwesomeAssertions;
using ModelViewer.Loading;
using Xunit;

namespace ModelViewer.UnitTests;

public sealed class ModelFolderTest : IDisposable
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

        var models = ModelFolder.Open(Path.Combine(_folder.Path, "b.glb"));

        (models.Position, models.Count).Should().Be((2, 3));
        models.Move(1);
        models.Current.Should().EndWith("c.x");
        models.Move(1);
        models.Current.Should().EndWith("a.FBX");
        models.Move(-1);
        models.Current.Should().EndWith("c.x");
    }

    [Fact]
    public void Open_KeepsAFileThatDoesNotExist()
    {
        ModelFolder.Open(Path.Combine(_folder.Path, "lost.fbx")).Current.Should().EndWith("lost.fbx");
    }

    [Fact]
    public void Move_DoesNothing_InAnEmptyFolder()
    {
        var models = ModelFolder.Open(_folder.Path);

        models.Move(1);

        models.Current.Should().BeNull();
    }
}
