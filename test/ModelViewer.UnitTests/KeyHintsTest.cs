using AwesomeAssertions;
using ModelViewer.Drawing;
using Xunit;

namespace ModelViewer.UnitTests;

public class KeyHintsTest
{
    [Theory]
    [InlineData(1, 3)]
    [InlineData(10000, 1)]
    public void Arrange_KeepsEveryHint_InOrder(int width, int rowCount)
    {
        KeyHint[] hints = [new("W", "Wireframe"), new("G", "Ground"), new("H", "Help")];

        var rows = KeyHints.Arrange(hints, width);

        rows.Should().HaveCount(rowCount);
        rows.SelectMany(row => row).Should().Equal(hints);
    }
}
