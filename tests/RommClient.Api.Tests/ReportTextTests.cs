using RommClient.Api.Reports;

namespace RommClient.Api.Tests;

/// <summary>Tests for report text.</summary>
public sealed class ReportTextTests
{
    [Theory]
    [InlineData(null, null)]
    [InlineData("", null)]
    [InlineData("   \n\t ", null)]
    [InlineData("  hello  ", "hello")]
    [InlineData("a\r\nb\rc", "a\nb\nc")]
    [InlineData("tab\there", "tab\there")]
    [InlineData("nul\0bell\a", "nulbell")]
    public void Text_is_cleaned(string? input, string? expected) => Assert.Equal(expected, ReportText.Clean(input));

    [Fact]
    public void The_tail_keeps_the_end_of_a_long_text()
    {
        Assert.Equal("short", ReportText.Tail("short", 100));
        string tail = ReportText.Tail("0123456789", 4)!;
        Assert.EndsWith("6789", tail);
        Assert.DoesNotContain("012345", tail);
    }

    [Theory]
    [InlineData("a@b.co", true)]
    [InlineData("first.last@sub.example.com", true)]
    [InlineData("nobody", false)]
    [InlineData("@example.com", false)]
    [InlineData("a@@b.co", false)]
    [InlineData("a b@c.co", false)]
    [InlineData("a@b", false)]
    [InlineData("a@b.", false)]
    public void An_email_address_is_recognised(string text, bool ok) => Assert.Equal(ok, ReportText.LooksLikeEmail(text));
}
