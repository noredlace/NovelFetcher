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
        public required string NovelIdentifier { get; set; }
        public required string NovelName { get; set; }
        public required string Author { get; set; }
        public required string URL { get; set; }
        public required string? CoverImageURL {  get; set; }
        public required bool IsEnabled { get; set; }
        public bool RunOnce { get; set; }
        public int Loop { get; set; }
        public required string TitleXPath { get; set; }
        public required string BodyXPath { get; set; }
        public string? NextButtonXPath { get; set; }
        public List<string>? PopupXPath { get; set; }
        public string? TitleClassName { get; set; }
        public string? BodyClassName { get; set; }
        public string? TitleID { get; set; }
        public string? BodyID { get; set; }
        public string? PopupID { get; set; }
        public string? CSS { get; set; }
        public string? NavigationKey { get; set; }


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
            //driverExecutablePath = "C:\\Users\\nored\\Downloads\\chromedriver.exe";

            var retPub = new Epub(this.NovelName, this.Author);

            using (var driver = UndetectedChromeDriver.Create(driverExecutablePath: driverExecutablePath))
            {
                driver.Manage().Timeouts().ImplicitWait = TimeSpan.FromSeconds(30);


                //var driverExecutablePath = $@"chromedriver.exe";

                //using var driver = UndetectedChromeDriver.Create(
                //    driverExecutablePath: driverExecutablePath);

                //driver.Manage().Timeouts().ImplicitWait = TimeSpan.FromSeconds(30);

                NovelSite novelToParse = this;

                var currentURL = novelToParse.URL;

                driver.Navigate().GoToUrl(currentURL);// = currentURL;

                var folderName = DateTime.Now.ToString("yyyyMMdd-HHmmss") +  "-" + novelToParse.NovelIdentifier;

                var novelDirectory = System.IO.Directory.CreateDirectory(folderName);

                //if (novelToParse.CoverImageURL != null && novelToParse.CoverImageURL != string.Empty && novelToParse.CoverImageURL != "")
                //{
                //    var coverTitle = $"<h1>{novelToParse.NovelIdentifier}</h1>";

                //    SaveImage(novelToParse.CoverImageURL, "cover.jpg", ImageFormat.Jpeg);

                //    using (var jpgStream = new FileStream("cover.jpg", FileMode.Open))
                //    {
                //        retPub.AddResource("cover.jpg", EpubResourceType.JPEG, jpgStream);
                //    }

                //    var coverImage = $"<div><img src='cover.jpg'</div>";

                //    retPub.AddSection("Cover", coverImage);

                //}

                if (novelToParse.CSS != null)
                {
                    File.WriteAllText(novelDirectory.FullName + $"\\stylesheet.css", novelToParse.CSS);

                    File.WriteAllText($"style.css", novelToParse.CSS);

                    using (var cssSteam = new FileStream("style.css", FileMode.Open))
                    {
                        retPub.AddResource("style.css", EpubResourceType.CSS, cssSteam);
                    }
                }

                if (novelToParse.PopupXPath != null)
                {
                    foreach (var popup in novelToParse.PopupXPath)
                    {
                        try
                        {
                            var popupModal = driver.FindElement(By.XPath(popup));
                            popupModal.Click();

                        }
                        catch (Exception ex)
                        {
                            Console.WriteLine($"No Popup Found. Continuing On. {ex.Message}");
                        }
                    }
                }

                var step = "";

                var chapterLoop = 1;

                var prevUrl = currentURL;

                while (chapterLoop <= novelToParse.Loop)
                {
                    try
                    {

                        if (chapterLoop != 0 && prevUrl == driver.Url)
                        { continue; }

                        prevUrl = driver.Url;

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

                        var bodyHTML = xhtmlStart + bodyTxt.GetAttribute("innerHTML") + xhtmlEnd;

                        retPub.AddSection(fileName, bodyTxt.GetAttribute("innerHTML"));

                        File.WriteAllText(novelDirectory.FullName + $"\\{fileName}.xhtml", bodyHTML);

                        Thread.Sleep(2000);
                    }
                    catch (Exception ex)
                    {
                        Console.WriteLine($"Error getting {step} on {driver.Url}. {ex.Message}");
                        break;
                    }

                    if (novelToParse.RunOnce)
                    {
                        break;
                    }

                    try
                    {
                        step = "NextButton";

                        //Thread.Sleep(5000);

                        //var wait = new WebDriverWait(driver, TimeSpan.FromSeconds(10));

                        //var nextBtn = wait.Until(d =>
                        //{
                        //    var element = d.FindElement(By.XPath(novelToParse.NextButtonXPath));
                        //    return (element != null && element.Displayed && element.Enabled) ? element : null;
                        //});

                        var nextBtn = driver.FindElement(By.XPath(novelToParse.NextButtonXPath));

                        IJavaScriptExecutor js = (IJavaScriptExecutor)driver;

                        js.ExecuteScript("arguments[0].click();", nextBtn);

                        //nextBtn.Click();
                    }
                    catch (Exception ex)
                    {
                        Console.WriteLine(ex.Message);
                        Console.WriteLine($"No Next Button Found. Assuming this is the last Chapter available {driver.Url}");
                        break;
                    }

                    chapterLoop++;
                }

                retPub.Title += $" (1 - {chapterLoop})";

                using (var fs = new FileStream($"{folderName} (1 - {chapterLoop}).epub", FileMode.Create))
                {
                    retPub.Export(fs);
                }

            }

        }
    }
}
