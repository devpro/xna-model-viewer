using AwesomeAssertions;
using ModelViewer.Drawing;
using ModelViewer.Loading;
using Xunit;

namespace ModelViewer.UnitTests;

public sealed class ModelLoadingTest : IDisposable
{
    private readonly TemporaryFolder _folder = new();

    public void Dispose()
    {
        _folder.Dispose();
    }

    [Fact]
    public async Task Images_GivesEveryImage_ThenEnds()
    {
        var token = TestContext.Current.CancellationToken;
        using var loading = new ModelLoading(Path.Combine(AppContext.BaseDirectory, "Models", "dude.fbx"));

        var scene = await loading.Scene;
        var images = await loading.Images.ReadAllAsync(token).ToListAsync(token);

        scene.Parts.Should().HaveCount(5);
        images.Should().HaveCount(4, "two parts share an image");
        images.Should().OnlyContain(image => image.Error == null && image.Pixels!.Width == 1024);
    }

    [Fact]
    public async Task Images_ExplainsAnImageThatCannotBeRead()
    {
        var token = TestContext.Current.CancellationToken;
        _folder.Write("bad.png", "not an image");
        _folder.Write("bad.mtl", "newmtl bad\nmap_Kd bad.png\n");
        using var loading = new ModelLoading(_folder.Write("bad.obj", "mtllib bad.mtl\nusemtl bad\nv 0 0 0\nv 1 0 0\nv 0 1 0\nf 1 2 3\n"));

        var images = await loading.Images.ReadAllAsync(token).ToListAsync(token);

        images.Should().ContainSingle().Which.Error.Should().Contain("bad.png");
    }

    [Fact]
    public async Task Images_Ends_WhenTheFileCannotBeRead()
    {
        using var loading = new ModelLoading("nowhere.fbx");

        await FluentActions.Awaiting(() => loading.Images.Completion.WaitAsync(TimeSpan.FromSeconds(5), TestContext.Current.CancellationToken))
            .Should().NotThrowAsync("nothing more can come");
    }

    [Fact]
    public async Task Scene_ExplainsAMissingFile()
    {
        using var loading = new ModelLoading("nowhere.fbx");

        await FluentActions.Awaiting(() => loading.Scene).Should().ThrowAsync<ModelLoadException>();
    }
}
