using OpenQA.Selenium;
using OpenQA.Selenium.Chrome;
using SeleniumUndetectedChromeDriver;
using QuickEPUB;

namespace WebScrape
{
    public class NovelSite
    {
        /// <summary>
        /// Name of the epub File
        /// </summary>
        public string NovelIdentifier { get; set; } = "";
        public string NovelName { get; set; } = "";
        public string Author { get; set; } = "Unknown";
        public string URL { get; set; } = "";
        public string CoverImageURL { get; set; } = "";
        public bool IsEnabled { get; set; } = false;
        public bool RunFirstChapterOnly { get; set; } = false;
        public int Loop { get; set; } = 0;
        public string TitleXPath { get; set; } = "";
        public string BodyXPath { get; set; } = "";
        public string NextButtonXPath { get; set; } = "";
        public string TitleClassName { get; set; } = "";
        public string BodyClassName { get; set; } = "";
        public string TitleID { get; set; } = "";
        public string BodyID { get; set; } = "";
        public string CSS { get; set; } = "";
        public string[] ExcludedSelectors { get; set; } = Array.Empty<string>();
        public int StartingChapterNumber { get; set; } = 1;

        /// <summary>
        /// Clones the chapter body and removes junk from the clone:
        /// - elements that are hidden on the live page (anti-scraping text hidden with CSS, aria-hidden, display:none, etc.)
        /// - script/style/noscript/iframe tags
        /// - anything matching the novel's ExcludedSelectors (arguments[1])
        /// Hidden-ness has to be checked on the live element (computed style), so original and clone are walked in parallel.
        /// </summary>
        private const string CleanBodyScript = @"
            var root = arguments[0];
            var selector = arguments[1];
            var clone = root.cloneNode(true);
            var orig = root.querySelectorAll('*');
            var copy = clone.querySelectorAll('*');

            function isHidden(el) {
                var tag = el.tagName.toLowerCase();
                if (tag === 'br' || tag === 'hr' || tag === 'img') return false;
                if (el.getAttribute('aria-hidden') === 'true') return true;
                var s = window.getComputedStyle(el);
                if (s.display === 'none' || s.visibility === 'hidden') return true;
                if (parseFloat(s.fontSize) === 0) return true;
                if (s.clipPath === 'inset(50%)' || s.clip === 'rect(0px, 0px, 0px, 0px)') return true;
                if ((s.position === 'absolute' || s.position === 'fixed') && el.offsetWidth <= 1 && el.offsetHeight <= 1) return true;
                return false;
            }

            var hiddenRemoved = 0;
            var hiddenTextLength = 0;
            var toRemove = [];
            for (var i = 0; i < orig.length; i++) {
                if (isHidden(orig[i])) {
                    toRemove.push(copy[i]);
                    hiddenRemoved++;
                    hiddenTextLength += (orig[i].textContent || '').trim().length;
                }
            }
            toRemove.forEach(el => el.remove());

            clone.querySelectorAll('script, style, noscript, iframe').forEach(el => el.remove());

            // Only look for elements if the selector isn't the dummy empty selector
            if (selector !== ':not(*)') {
                clone.querySelectorAll(selector).forEach(el => el.remove());
            }

            return {
                html: clone.innerHTML,
                hiddenRemoved: hiddenRemoved,
                hiddenTextLength: hiddenTextLength,
                keptTextLength: (clone.textContent || '').trim().length
            };
        ";

        /// <summary>
        /// Removes zero-width / invisible characters that some sites inject as watermarks.
        /// </summary>
        public static string StripInvisibleChars(string html)
        {
            var pattern = "[" + "\u200B-\u200D\u2060\uFEFF\u00AD" + "]";
            return System.Text.RegularExpressions.Regex.Replace(html, pattern, "");
        }

        public string ReplaceInvalidChars(string filename)
        {
            return string.Join("-", filename.Split(Path.GetInvalidFileNameChars()));
        }

        //public void SaveImage(string imageUrl, string filename, ImageFormat format)
        //{
        //    try
        //    {
        //        WebClient client = new WebClient();
        //        Stream stream = client.OpenRead(imageUrl);
        //        Bitmap bitmap; bitmap = new Bitmap(stream);

        //        if (bitmap != null)
        //        {
        //            bitmap.Save(filename, format);
        //        }

        //        stream.Flush();
        //        stream.Close();
        //        client.Dispose();
        //    }
        //    catch (Exception ex) { }
        //}

        public void ScrapeWebNovel(string driverExecutablePath)
        {
            var retPub = new Epub(this.NovelName, this.Author);

            using (var driver = UndetectedChromeDriver.Create(driverExecutablePath: driverExecutablePath))
            {
                driver.Manage().Timeouts().ImplicitWait = TimeSpan.FromSeconds(30);

                NovelSite novelToParse = this;

                var currentURL = novelToParse.URL;

                driver.Navigate().GoToUrl(currentURL);// = currentURL;

                var folderName = DateTime.Now.ToString("yyyyMMdd-HHmmss") +  "-" + novelToParse.NovelIdentifier;

                var novelDirectory = System.IO.Directory.CreateDirectory(folderName);

                if (novelToParse.CSS != null)
                {
                    File.WriteAllText(novelDirectory.FullName + $"\\stylesheet.css", novelToParse.CSS);

                    File.WriteAllText($"style.css", novelToParse.CSS);

                    using (var cssSteam = new FileStream("style.css", FileMode.Open))
                    {
                        retPub.AddResource("style.css", EpubResourceType.CSS, cssSteam);
                    }
                }


                var step = "";

                var chapterLoop = 1;

                var chaptersSaved = 0;

                while (chapterLoop <= novelToParse.Loop)
                {
                    try
                    {
                        Thread.Sleep(5000);

                        step = "Title";
                        var titleTxt = driver.FindElement(By.XPath(novelToParse.TitleXPath));

                        var fileName = ReplaceInvalidChars(String.Format("{0:00000}", chapterLoop) + " - " + titleTxt.Text);

                        step = "Body";
                        var bodyTxt = driver.FindElement(By.XPath(novelToParse.BodyXPath));

                        string xhtmlStart = $@"<?xml version='1.0' encoding='utf-8'?>
<html xmlns=""http://www.w3.org/1999/xhtml"">
<head>
  <h1>{titleTxt.Text}</h1>
</head>
<body>";

                        string xhtmlEnd = $@"</body>
</html>";

                        var js = (IJavaScriptExecutor)driver;

                        string combinedSelector = novelToParse.ExcludedSelectors.Length > 0 ? string.Join(", ", novelToParse.ExcludedSelectors) : ":not(*)";

                        var result = (IDictionary<string, object>)js.ExecuteScript(CleanBodyScript, bodyTxt, combinedSelector);

                        var cleanHTML = StripInvisibleChars((string)result["html"]);
                        var hiddenRemoved = Convert.ToInt32(result["hiddenRemoved"]);
                        var hiddenTextLength = Convert.ToInt32(result["hiddenTextLength"]);
                        var keptTextLength = Convert.ToInt32(result["keptTextLength"]);

                        Console.WriteLine($"[{novelToParse.NovelIdentifier}] {fileName}: removed {hiddenRemoved} hidden element(s) ({hiddenTextLength} chars of hidden text), kept {keptTextLength} chars.");
                        // Some sites (e.g. fenrirealm) hide far more junk than real text, so only warn when
                        // the cleaned chapter is nearly empty, which suggests real content was removed or didn't load.
                        if (keptTextLength < 500)
                        {
                            Console.WriteLine($"[{novelToParse.NovelIdentifier}] WARNING: only {keptTextLength} chars of visible text on {driver.Url}. Check this chapter.");
                        }

                        retPub.AddSection(fileName, cleanHTML);

                        File.WriteAllText(novelDirectory.FullName + $"\\{fileName}.xhtml", xhtmlStart + cleanHTML + xhtmlEnd);

                        chaptersSaved++;

                        Thread.Sleep(2000);
                    }
                    catch (Exception ex)
                    {
                        Console.WriteLine($"Error getting {step} on {driver.Url}. {ex.Message}");
                    }

                    // Stop before clicking Next on the last chapter, so we don't load a page we won't scrape
                    if (novelToParse.RunFirstChapterOnly || chapterLoop >= novelToParse.Loop)
                    {
                        break;
                    }

                    try
                    {
                        step = "NextButton";
                        
                        //switch to javascript button clicks to prevent when element is at the bottom of scroll page
                        var nextBtn = driver.FindElement(By.XPath(novelToParse.NextButtonXPath));

                        IJavaScriptExecutor js = (IJavaScriptExecutor)driver;

                        js.ExecuteScript("arguments[0].click();", nextBtn);
                    }
                    catch (Exception ex)
                    {
                        Console.WriteLine(ex.Message);
                        Console.WriteLine($"No Next Button Found. Assuming this is the last Chapter available {driver.Url}");
                        break;
                    }

                    chapterLoop++;
                }

                if (chaptersSaved == 0)
                {
                    Console.WriteLine($"[{novelToParse.NovelIdentifier}] No chapters saved; skipping EPUB.");
                    return;
                }

                var firstChapter = novelToParse.StartingChapterNumber;
                var lastChapter = novelToParse.StartingChapterNumber + chaptersSaved - 1;
                var chapterRange = firstChapter == lastChapter ? $"{firstChapter}" : $"{firstChapter} - {lastChapter}";

                retPub.Title += $" ({chapterRange})";

                using (var fs = new FileStream($"{folderName} ({chapterRange}).epub", FileMode.Create))
                {
                    retPub.Export(fs);
                }

                Console.WriteLine($"[{novelToParse.NovelIdentifier}] Saved {chaptersSaved} chapter(s) to EPUB ({chapterRange}).");

            }

        }
    }
}
