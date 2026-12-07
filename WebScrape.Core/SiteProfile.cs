namespace WebScrape
{
    /// <summary>Which site a novel is on. Picks the shared scraping settings in SiteProfiles.</summary>
    public enum Site
    {
        /// <summary>No shared profile: the novel sets its own XPaths.</summary>
        None,
        Fenrirealm,
        JadeScrolls,
    }

    /// <summary>
    /// Scraping settings that are the same for every novel on a site (XPaths, cleanup, lock detection).
    /// A novel picks one with Novel.Site; any value the novel sets itself overrides the profile.
    /// </summary>
    public class SiteProfile
    {
        public string TitleXPath { get; set; } = "";
        public string BodyXPath { get; set; } = "";
        public string NextButtonXPath { get; set; } = "";
        public string[] ExcludedSelectors { get; set; } = Array.Empty<string>();
        public string LockedSelector { get; set; } = "";
        /// <summary>CSS selector for a loading placeholder inside the chapter body; while it matches, the chapter isn't loaded yet.</summary>
        public string NotReadySelector { get; set; } = "";
        public string CSS { get; set; } = "";
    }

    public static class SiteProfiles
    {
        public static readonly IReadOnlyDictionary<Site, SiteProfile> All = new Dictionary<Site, SiteProfile>
        {
            [Site.Fenrirealm] = new SiteProfile
            {
                // Old XPaths (fenrirealm layout before Nov 2026):
                //TitleXPath = "//*[@id=\"reader-area\"]/div/div[2]/div[1]/h2",
                //BodyXPath = "//*[@id=\"reader-area\"]/div/div[2]",
                //NextButtonXPath = "//*[@id=\"reader-area\"]/div/div[2]/div[6]/button[2]",
                TitleXPath = "//div[contains(@class,'chapter-view')]//h2",
                BodyXPath = "//div[starts-with(@id,'reader-area-')]",
                NextButtonXPath = "//button[normalize-space()='Next Chapter']",
                ExcludedSelectors = new[]
                {
                    "div[aria-hidden='true']", // Hides aria-hidden divs
                    ".ads-banner",             // Hides elements with class 'ads-banner'
                    "script",                  // Hides all script tags
                    "#comments"                // Hides the comments section container
                },
                // Before the real text, the chapter area shows a spinner with "Verifying access…". ChapterWait must not take
                // that for the chapter (spike S1 saved a 21-char stub; ADR 0005). Matched by the spinner icon, not the wording.
                NotReadySelector = ".lucide-loader-circle",
            },

            // Client-rendered (Next.js). Chapter text only exists after the page's JavaScript runs.
            [Site.JadeScrolls] = new SiteProfile
            {
                TitleXPath = "//div[@class='chp-header']", // "Chapter N" (h3.chpt-counter) + name (h1.chpt-title)
                BodyXPath = "//div[contains(@class,'novel-reader-content')]",
                // Three buttons share id chpt_next_btn; the floating arrow may only turn pages in page mode, so use the labelled one.
                NextButtonXPath = "//button[@id='chpt_next_btn'][.//span[normalize-space()='Next chapter']][not(@disabled)]",
                LockedSelector = ".LockedContent, .loC-wrapper", // paid chapters show a 100-char teaser + buy box
            },
        };
    }
}
