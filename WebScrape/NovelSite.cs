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

        public void ScrapeWebNovel()
        {
            //Call the chromedriver created in bin folder
            var driverExecutablePath = $@"chromedriver.exe";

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

                while (chapterLoop <= novelToParse.Loop)
                {
                    try
                    {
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

                        var bodyHTML = xhtmlStart + js.ExecuteScript(@"
                            var clone = arguments[0].cloneNode(true);
                            var selector = arguments[1];
    
                            // Only look for elements if the selector isn't the dummy empty selector
                            if (selector !== ':not(*)') {
                                var excluded = clone.querySelectorAll(selector);
                                excluded.forEach(el => el.remove());
                            }
    
                            return clone.innerHTML;
                        ", bodyTxt, combinedSelector) + xhtmlEnd;

                        retPub.AddSection(fileName, bodyTxt.GetAttribute("innerHTML"));

                        File.WriteAllText(novelDirectory.FullName + $"\\{fileName}.xhtml", bodyHTML);

                        Thread.Sleep(2000);
                    }
                    catch (Exception ex)
                    {
                        Console.WriteLine($"Error getting {step} on {driver.Url}. {ex.Message}");
                    }

                    if (novelToParse.RunFirstChapterOnly)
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

                retPub.Title += $" ({novelToParse.StartingChapterNumber} - {novelToParse.StartingChapterNumber + chapterLoop})";

                using (var fs = new FileStream($"{folderName} ({novelToParse.StartingChapterNumber} - {novelToParse.StartingChapterNumber + chapterLoop}).epub", FileMode.Create))
                {
                    retPub.Export(fs);
                }

            }

        }
    }
}
