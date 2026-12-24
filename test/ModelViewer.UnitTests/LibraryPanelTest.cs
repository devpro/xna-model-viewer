using AwesomeAssertions;
using Microsoft.Xna.Framework;
using ModelViewer.Drawing;
using ModelViewer.Loading;
using Xunit;

namespace ModelViewer.UnitTests;

public sealed class LibraryPanelTest : IDisposable
{
    private readonly TemporaryFolder _folder = new();

    public void Dispose()
    {
        _folder.Dispose();
    }

    [Theory]
    [InlineData(0, 0)]
    [InlineData(50, 45)]
    [InlineData(99, 90)]
    public void GetFirstRow_KeepsTheSelectionOnTheScreen(int selected, int first)
    {
        LibraryPanel.GetFirstRow(selected, 100, 10).Should().Be(first);
    }

    [Theory]
    [InlineData(600)]
    [InlineData(150)]
    public void FindRow_ReachesEveryPack_ThenItsModels(int height)
    {
        foreach (var name in new[] { "a/1.glb", "b/1.glb", "b/2.glb", "c/1.glb" })
        {
            _folder.Write(name);
        }

        var library = ModelLibrary.Open(_folder.Path);
        for (var pack = 0; pack < 3; pack++)
        {
            library.SelectPack(pack);

            var rows = Enumerable.Range(0, height).Select(y => LibraryPanel.FindRow(new Point(10, y), library, height)).OfType<LibraryRow>().ToList();

            rows.Should().Contain(new LibraryRow(true, pack), "the current pack is on the screen");
            rows.Should().Contain(new LibraryRow(false, 0));
            rows.Should().OnlyContain(row => row.Index < (row.IsPack ? 3 : library.Pack!.Files.Count));
            if (height == 600)
            {
                rows.Where(row => row.IsPack).Distinct().Should().HaveCount(3, "every pack is shown when there is room");
            }
        }

        LibraryPanel.FindRow(new Point(LibraryPanel.Width, 40), library, height).Should().BeNull();
    }

    [Fact]
    public void Shorten_KeepsALongNameInThePanel()
    {
        Hud.Measure(LibraryPanel.Shorten(new string('A', 200)), 2).Should().BeLessThan(LibraryPanel.Width - 12);
        LibraryPanel.Shorten("knight.glb").Should().Be("knight.glb");
    }
}
