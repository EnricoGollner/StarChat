using StarChat.Core.Data.DTOs.Chat;

namespace StarChat.Tests.Services;

public class MessageFormattingTests
{
    private static List<ConversationText.FormatSegment> F(string t) => ConversationText.Format(t);

    [Fact]
    public void Bold_Italic_Code()
    {
        var s = F("a **b** *c* _d_ `e`");
        Assert.Contains(s, x => x.Text == "b" && x.Style == FormatStyle.Bold);
        Assert.Contains(s, x => x.Text == "c" && x.Style == FormatStyle.Italic);
        Assert.Contains(s, x => x.Text == "d" && x.Style == FormatStyle.Italic);
        Assert.Contains(s, x => x.Text == "e" && x.Style == FormatStyle.Code);
    }

    [Fact]
    public void Nested_BoldItalic()
    {
        var s = F("**a *b* c**");
        Assert.Contains(s, x => x.Text == "b" && x.Style == (FormatStyle.Bold | FormatStyle.Italic));
    }

    [Fact]
    public void CodeBlock_IsLiteral()
    {
        var s = F("antes\n```\n**x** <b>\n```\ndepois");
        var block = Assert.Single(s, x => x.Style == FormatStyle.Block);
        Assert.Equal("**x** <b>", block.Text);
    }

    [Fact]
    public void InlineCode_IsLiteral()
    {
        var s = F("`**x**`");
        Assert.Equal(new ConversationText.FormatSegment("**x**", FormatStyle.Code), Assert.Single(s));
    }

    [Fact]
    public void UnclosedMarkers_StayLiteral()
    {
        Assert.Equal("**a *b _c `d", string.Concat(F("**a *b _c `d").Select(x => x.Text)));
        Assert.All(F("snake_case_name"), x => Assert.Equal(FormatStyle.None, x.Style));
    }

    [Fact]
    public void Links_AreClickableAndTrimmed()
    {
        var s = F("veja **https://exemplo.com/a?b=1**. ok");
        var link = Assert.Single(s, x => x.Url is not null);
        Assert.Equal("https://exemplo.com/a?b=1", link.Url);
        Assert.Equal(FormatStyle.Bold, link.Style);
    }

    [Fact]
    public void Links_UnderscoresInsideUrlAreNotItalic()
    {
        var link = Assert.Single(F("https://x.com/a_b_c"), x => x.Url is not null);
        Assert.Equal("https://x.com/a_b_c", link.Url);
        Assert.Equal(FormatStyle.None, link.Style);
    }

    [Theory]
    [InlineData("javascript:alert(1)")]
    [InlineData("[x](javascript:alert(1))")]
    [InlineData("data:text/html,<script>alert(1)</script>")]
    [InlineData("ftp://x.com/a")]
    public void NonHttpSchemes_NeverBecomeLinks(string text) => Assert.All(F(text), x => Assert.Null(x.Url));

    [Theory]
    [InlineData("<script>alert(1)</script>")]
    [InlineData("**<img src=x onerror=alert(1)>**")]
    [InlineData("`<b>`")]
    [InlineData("```<svg onload=1>```")]
    public void Html_IsKeptAsPlainText(string text)
    {
        var joined = string.Concat(F(text).Select(x => x.Text));
        Assert.Contains("<", joined);
        Assert.All(F(text), x => Assert.Null(x.Url));
    }

    [Fact]
    public void Link_WithQuoteCannotBreakOut()
    {
        var link = Assert.Single(F("https://x.com/\"onmouseover=\"alert(1)"), x => x.Url is not null);
        Assert.Equal("https://x.com/", link.Url);
    }

    [Fact]
    public void Mentions_ArePreservedAsText()
    {
        var s = F("oi @[Ana *Lima*] e **@[Bia]**");
        Assert.Contains(s, x => x.Text.Contains("@Ana *Lima*") && x.Style == FormatStyle.None);
        Assert.Contains(s, x => x.Text == "@Bia" && x.Style == FormatStyle.Bold);
    }

    [Fact]
    public void EmptyAndNull() { Assert.Empty(F("")); Assert.Empty(ConversationText.Format(null)); }

    [Fact]
    public void Pathological_InputTerminates()
    {
        string text = string.Concat(Enumerable.Repeat("*a _b `c ", 800));
        Assert.NotEmpty(F(text));
    }
}
