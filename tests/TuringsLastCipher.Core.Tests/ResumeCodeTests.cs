using TuringsLastCipher.Core.Scenes;

namespace TuringsLastCipher.Core.Tests;

public class ResumeCodeTests
{
    private static readonly Story Story = new([new Scene("intro", "Start."), new Scene("ch3_morcom", "Later.")], "intro");

    [Fact]
    public void CodeIsSixUnambiguousSymbolsInTwoGroups()
    {
        string code = ResumeCode.For("ch3_morcom");
        Assert.Matches("^[A-HJ-NP-Z2-9]{3}-[A-HJ-NP-Z2-9]{3}$", code);
    }

    /// <summary>
    /// Players write these down. If this fails, the algorithm changed and every code already
    /// noted on paper stopped working — change it back rather than updating the expectation.
    /// </summary>
    [Fact]
    public void CodeNeverChangesForAScene() => Assert.Equal("YQR-8MX",ResumeCode.For("ch3_morcom"));

    [Theory]
    [InlineData("{0}")]
    [InlineData("{1}")]
    [InlineData("  {2} ")]
    public void CodeIsFoundHoweverItIsTyped(string format)
    {
        string code = ResumeCode.For("ch3_morcom");
        string plain = code.Replace("-", "");
        string typed = string.Format(format, code, plain.ToLowerInvariant(), code.Replace("-", " "));

        Assert.True(Story.TryResume(typed, out Scene scene));
        Assert.Equal("ch3_morcom", scene.Id);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("ABC-DE")]
    [InlineData("ZZZ-ZZZ")]
    public void UnknownOrMalformedCodesFindNothing(string? code) => Assert.False(Story.TryResume(code, out _));
}
