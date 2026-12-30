using AwesomeAssertions;
using Showroom.Loading;
using Xunit;

namespace Showroom.UnitTests;

public class SoundsTest
{
    [Theory]
    [InlineData(44100, 1)]
    [InlineData(48000, 1)]
    [InlineData(96000, 2)]
    [InlineData(192000, 4)]
    public void GetStep_brings_the_rate_down_to_what_MonoGame_plays(int rate, int expected)
    {
        Sounds.GetStep(rate).Should().Be(expected);
    }

    [Fact]
    public void Join_mixes_the_samples_of_each_side_apart()
    {
        // holds left and right, four times
        float[] samples = [0.2f, -0.2f, 0.4f, -0.4f, 1, 0, 1, 0];

        var count = Sounds.Join(samples, samples.Length, 2, 2);

        count.Should().Be(4);
        samples[..4].Should().BeEquivalentTo([0.3f, -0.3f, 1, 0], options => options.WithStrictOrdering().Using<float>(c => c.Subject.Should().BeApproximately(c.Expectation, 0.0001f)).WhenTypeIs<float>());
    }
}
