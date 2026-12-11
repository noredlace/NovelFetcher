using WebScrape;

namespace WebScrape.Tests;

/// <summary>The web UI's chapter viewer: a volume's chapters and one chapter's text (temp folder, no browser).</summary>
public class ChapterViewerTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "webscrape-tests-" + Guid.NewGuid().ToString("N"));
    private readonly NovelStore _store;

    public ChapterViewerTests()
    {
        _store = new NovelStore("GW", _root);
        var state = new NovelState { NovelIdentifier = "GW" };
        foreach (var number in new[] { 0, 1, 2, 100, 101, 250 })
        {
            _store.SaveChapter(state, number, $"Chapter {number}", $"https://example.com/{number}", $"<p>Text of chapter {number}.</p>");
        }
        _store.SaveState(state);
    }

    public void Dispose() => Directory.Delete(_root, recursive: true);

    [Fact]
    public void ChaptersIn_ListsOnlyThatVolume_WithChapterZeroInVolumeOne()
    {
        Assert.Equal(new[] { 0, 1, 2, 100 }, ChapterViewer.ChaptersIn(_root, "GW", 1).Select(c => c.Number));
        Assert.Equal(new[] { 101 }, ChapterViewer.ChaptersIn(_root, "GW", 101).Select(c => c.Number));
        Assert.Empty(ChapterViewer.ChaptersIn(_root, "GW", 501));
        Assert.All(ChapterViewer.ChaptersIn(_root, "GW", 1), c => Assert.True(c.Size > 0));
    }

    [Fact]
    public void ChaptersIn_OfANovelThatNeverRan_IsEmpty_AndCreatesNothing()
    {
        Assert.Empty(ChapterViewer.ChaptersIn(_root, "Never", 1));
        Assert.False(Directory.Exists(Path.Combine(_root, "Never")));
    }

    [Fact]
    public void Read_GivesTheBody_AndNeighboursAcrossVolumes()
    {
        var chapter = ChapterViewer.Read(_root, "GW", 100)!;

        Assert.Equal("<p>Text of chapter 100.</p>", chapter.BodyHtml);
        Assert.Equal("Text of chapter 100.".Length, chapter.TextLength);
        Assert.Equal(2, chapter.Previous);
        Assert.Equal(101, chapter.Next);
        Assert.Null(ChapterViewer.Read(_root, "GW", 0)!.Previous);
        Assert.Null(ChapterViewer.Read(_root, "GW", 250)!.Next);
    }

    [Fact]
    public void Read_CleansLikeTheEpub()
    {
        // Saved before a filter improvement: invisible characters and HTML-style void tags are cleaned on the way out.
        File.WriteAllText(Path.Combine(_store.ChaptersDirectory, "00002.xhtml"), "<html><body><p>A​b&nbsp;c<br></p></body></html>");

        Assert.Equal("<p>Ab&#160;c<br /></p>", ChapterViewer.Read(_root, "GW", 2)!.BodyHtml);
    }

    [Fact]
    public void Read_UnknownChapter_MissingFile_OrBadNames_IsNull()
    {
        Assert.Null(ChapterViewer.Read(_root, "GW", 3));
        Assert.Null(ChapterViewer.Read(_root, "Never", 1));
        Assert.Null(ChapterViewer.Read(_root, "../GW", 1));

        File.Delete(Path.Combine(_store.ChaptersDirectory, "00101.xhtml"));
        Assert.Null(ChapterViewer.Read(_root, "GW", 101));

        // A state.json pointing outside the chapters folder is not followed.
        var state = _store.LoadState()!;
        state.Chapters.Single(c => c.Number == 250).File = "../state.json";
        _store.SaveState(state);
        Assert.Null(ChapterViewer.Read(_root, "GW", 250));
    }

    [Fact]
    public void Document_EncodesTheTitle_AndAddsTheNovelCss()
    {
        var page = ChapterViewer.Document("<b>Ch 1</b>", "<p>x</p>", "p { color: red; }");

        Assert.Contains("<title>&lt;b&gt;Ch 1&lt;/b&gt;</title>", page);
        Assert.Contains("<style>p { color: red; }</style>", page);
        Assert.Contains("<p>x</p>", page);
        Assert.DoesNotContain("<style></style>", ChapterViewer.Document("t", "", ""));
    }

    [Theory]
    [InlineData("<p>Hello</p><p></p><p>world</p>", 11)]
    [InlineData("<p>a&#160;&amp;b</p>", 4)]
    [InlineData("", 0)]
    public void TextLength_CountsVisibleText(string html, int expected)
    {
        Assert.Equal(expected, ChapterViewer.TextLength(html));
    }
}
