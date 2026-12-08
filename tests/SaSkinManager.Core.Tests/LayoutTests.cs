using SaSkinManager.Core;
using Xunit;

namespace SaSkinManager.Core.Tests;

public class LayoutTests
{
    [Fact]
    public void Normalize_drops_unknown_and_appends_missing()
    {
        Assert.Equal(new[] { "skins", "chars", "preview" },
            LayoutOrder.Normalize(new[] { "skins", "x", "chars", "skins" }, LayoutOrder.Panels));
        Assert.Equal(LayoutOrder.Panels, LayoutOrder.Normalize(null, LayoutOrder.Panels));
    }

    [Theory]
    [InlineData("skins", 0, "skins,chars,preview")]
    [InlineData("chars", 1, "preview,chars,skins")]
    [InlineData("chars", -1, "chars,preview,skins")]
    [InlineData("skins", 9, "chars,preview,skins")]
    public void MoveTo_moves_within_bounds(string key, int index, string expected) =>
        Assert.Equal(expected, string.Join(",", LayoutOrder.MoveTo(LayoutOrder.Panels, key, index)));

    [Theory]
    [InlineData(-50, 0)]
    [InlineData(10, 0)]
    [InlineData(120, 1)]
    [InlineData(300, 1)]
    [InlineData(330, 2)]
    [InlineData(9000, 2)]
    public void IndexAt_finds_the_column_under_the_mouse(double x, int expected) =>
        Assert.Equal(expected, LayoutOrder.IndexAt(x, new double[] { 100, 200, 100 }, 12));
}
