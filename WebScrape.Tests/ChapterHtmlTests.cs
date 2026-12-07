using System.Xml.Linq;
using WebScrape;

namespace WebScrape.Tests;

public class ChapterHtmlTests
{
    private static void AssertValidXml(string body) => XElement.Parse("<div>" + body + "</div>");

    [Fact]
    public void Nbsp_BecomesNumericEntity()
    {
        var clean = Novel.CleanChapterHtml("<p>* &nbsp; &nbsp; *</p>");
        Assert.Equal("<p>* &#160; &#160; *</p>", clean);
        AssertValidXml(clean);
    }

    [Theory]
    [InlineData("<p>***<br><br></p>", "<p>***<br /><br /></p>")]
    [InlineData("<p>a<br/>b<br />c</p>", "<p>a<br/>b<br />c</p>")]           // already closed: untouched
    [InlineData("<p><BR></p>", "<p><BR /></p>")]
    [InlineData("<hr class=\"sep\">", "<hr class=\"sep\" />")]
    [InlineData("<img src=\"a.png\" alt=\"x > y\">", "<img src=\"a.png\" alt=\"x > y\" />")] // '>' inside a quoted attribute
    [InlineData("<p>bread</p><break>", "<p>bread</p><break>")]              // not a void element (<br\b only)
    public void VoidElements_AreSelfClosed(string input, string expected)
    {
        Assert.Equal(expected, Novel.CleanChapterHtml(input));
    }

    [Fact]
    public void RealWorldSnippets_ParseAsXml()
    {
        // Shapes taken from saved chapters that failed strict parsing before the fix.
        AssertValidXml(Novel.CleanChapterHtml("<p tabindex=\"0\">***<br><br></p><p tabindex=\"0\">St. Vasilisa</p>"));
        AssertValidXml(Novel.CleanChapterHtml("<p>&lt; Chapter 9: The Demonic Path &gt;<br><br></p>"));
        AssertValidXml(Novel.CleanChapterHtml("<p>\"Doubled.\"<br><br>* &nbsp; &nbsp; * &nbsp; &nbsp; *</p>"));
        AssertValidXml(Novel.CleanChapterHtml("<!----><!----><p>Chapter 786<br><br>Thump!</p>"));
    }

    [Fact]
    public void InvisibleWatermarkChars_AreStripped()
    {
        // Zero-width space, soft hyphen, BOM, a variation selector, and fenrirealm's U+E0100-E0102 watermark.
        var input = "Te​xt­ wi﻿th️ mark" + char.ConvertFromUtf32(0xE0100) + char.ConvertFromUtf32(0xE0102) + "s";
        Assert.Equal("Text with marks", Novel.StripInvisibleChars(input));
        Assert.Equal("Text with marks", Novel.CleanChapterHtml(input));
    }

    [Fact]
    public void NormalPunctuation_IsKept()
    {
        const string text = "<p>“Why?” he said… it’s ‘Flash’ — again.</p>";
        Assert.Equal(text, Novel.CleanChapterHtml(text));
    }

    [Theory]
    [InlineData("Chapter 1\nPrologue", "Chapter 1 Prologue")]
    [InlineData("  Chapter 12 \r\n\t The Flash Mage  ", "Chapter 12 The Flash Mage")]
    [InlineData("Chapter 3", "Chapter 3")]
    public void NormalizeTitle_CollapsesWhitespace(string raw, string expected)
    {
        Assert.Equal(expected, Novel.NormalizeTitle(raw));
    }
}
