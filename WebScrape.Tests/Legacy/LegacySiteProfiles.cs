using WebScrape;

namespace WebScrape.Tests.Legacy
{
    /// <summary>
    /// FROZEN COPY of the site profiles from WebScrape.Core/SiteProfile.cs before they moved to config/sites.json
    /// (2026-12-07, phase 1d). Only used by MigrationTests. Edit config/sites.json instead.
    /// </summary>
    public static class LegacySiteProfiles
    {
        public static readonly IReadOnlyDictionary<string, SiteProfile> All = new Dictionary<string, SiteProfile>
        {
            ["Fenrirealm"] = new SiteProfile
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
            ["JadeScrolls"] = new SiteProfile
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
