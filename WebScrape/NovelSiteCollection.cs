
namespace WebScrape
{
    public class NovelSiteCollection
    {
        public List<NovelSite> NovelSites = new List<NovelSite>();

        public NovelSiteCollection() 
        {

            this.NovelSites.Add(new NovelSite
            {
                NovelIdentifier = "Reaper",
                NovelName = "Reaper of the Drifting Moon",
                Author = "Unknown",
                URL = "https://hennoveltranslations.com/episodes/reaper-of-the-drifting-moon-chapter-461",
                CoverImageURL = "",
                IsEnabled = false,
                RunFirstChapterOnly = false,
                Loop = 600,
                TitleXPath = "//div[@class='single-episode-title']//h1",
                BodyXPath = "//div[@class='episode-content']",
                NextButtonXPath = "//div[@class='next-episode']//a"
            });

            this.NovelSites.Add(new NovelSite
            {
                NovelIdentifier = "LoneSF",
                NovelName = "The Lone SF Transmigrator in the Otherworld Forum",
                Author = "Unknown",
                URL = "https://genesistudio.com/viewer/723",
                CoverImageURL = "",
                IsEnabled = false,
                RunFirstChapterOnly = false,
                Loop = 600,
                TitleXPath = "//html/body/div[1]/div[1]/div[1]/header/div/div/div[2]/div/p",
                BodyXPath = "//html/body/div[1]/div[1]/div[2]/div/div/div/div[1]",
                NextButtonXPath = "//html/body/div[1]/div[1]/div[2]/footer/div/div/div/div/a[2]",
                CSS = @"    .blue-box {
      border-style: solid;
      border-width: thick;
      border-color: blue;
      margin: auto;
      width: 50%;
    }	
    
    .silver-text {
      border-style: solid;
      border-width: thick;
      border-color: silver;
      margin: auto;
    }

    .gold-text {
      border-style: solid;
      border-width: thick;
      border-color: gold;
      margin: auto;
    }"
            });

            this.NovelSites.Add(new NovelSite
            {
                NovelIdentifier = "MonstruousGenius",
                NovelName = "I was mistaken as a monstruous genius",
                Author = "Unknown",
                URL = "https://woopread.com/series/i-was-mistaken-as-a-monstrous-genius-actor/chapter-1",
                CoverImageURL = "",
                IsEnabled = false,
                RunFirstChapterOnly = false,
                Loop = 500,
                TitleXPath = "//input[@id=\"wp-manga-current-chap\"]",
                BodyXPath = "//div[@class=\"reading-content\"]",
                NextButtonXPath = "//div[@class=\"nav-next \"]//a"
            });

            this.NovelSites.Add(new NovelSite
            {
                NovelIdentifier = "MonstruousGenius2",
                NovelName = "I was mistaken as a monstruous genius",
                Author = "Unknown",
                URL = "https://novelmx.com/manga/i-was-mistaken-as-a-monstrous-genius-actor/chapter-1/",
                CoverImageURL = "",
                IsEnabled = false,
                RunFirstChapterOnly = false,
                Loop = 500,
                TitleXPath = "//h1[@id='chapter-heading']",
                BodyXPath = "//div[@class='reading-content']",
                NextButtonXPath = "//div[@class='nav-next ']//a"
            });

            this.NovelSites.Add(new NovelSite
            {
                NovelIdentifier = "AcademyWeaponReplicator",
                NovelName = "Academy's Weapon Replicator",
                Author = "Unknown",
                URL = "https://www.dreambigtl.com/2024/02/awr-chapter-0-prologue.html",
                CoverImageURL = "",
                IsEnabled = false,
                RunFirstChapterOnly = false,
                Loop = 300,
                TitleXPath = "//h1[@class=\"entry-title\"]",
                BodyXPath = "//div[@id=\"post-body\"]",
                NextButtonXPath = "//a[text() = \"Next Chapter\"]"
            });

            this.NovelSites.Add(new NovelSite
            {
                NovelIdentifier = "IronBloodSwordHound",
                NovelName = "The return of the Iron Blood Sword Hound",
                Author = "Unknown",
                URL = "https://www.lightnovelworld.com/novel/the-return-of-the-iron-blood-sword-hound-1656/chapter-1",
                CoverImageURL = "https://cdn.novelupdates.com/images/2022/02/The-return-of-the-IronBlood-Sword-Hound.jpeg",
                IsEnabled = false,
                RunFirstChapterOnly = false,
                Loop = 1000,
                TitleXPath = "//span[@class='chapter-title']",
                BodyXPath = "//div[@id='chapter-container']",
                NextButtonXPath = "//a[@class='button nextchap ']"
            });

            this.NovelSites.Add(new NovelSite
            {
                NovelIdentifier = "RegressorsTale",
                NovelName = "A Regressors Tale of Cultivation",
                Author = "엄청난 (Tremendous)",
                URL = "https://wetriedtls.com/series/a-regressors-tale-of-cultivation/chapter-1",
                CoverImageURL = "https://cdn.novelupdates.com/images/2023/12/A-Regressors-Tale-of-Cultivation.jpg",
                IsEnabled = false,
                RunFirstChapterOnly = false,
                Loop = 1000,
                TitleXPath = "//div[@class='hidden lg:block lg:min-w-[240px]']/h1",
                BodyXPath = "//div[@id='reader-container']",
                NextButtonXPath = "//div[@class='flex flex-row gap-x-3 justify-center grow-0 px-4 py-3 rounded']/a"
            });

            this.NovelSites.Add(new NovelSite
            {
                NovelIdentifier = "LightningIsTheOnlyWay",
                NovelName = "Lightning Is the Only Way",
                Author = "Warmaisach",
                //URL = "https://www.lightnovelworld.com/novel/lightning-is-the-only-way-1485/chapter-1-30041322",
                URL = "https://www.lightnovelworld.com/novel/lightning-is-the-only-way-1485/chapter-384",
                CoverImageURL = "https://external-content.duckduckgo.com/iu/?u=https%3A%2F%2Fimages-na.ssl-images-amazon.com%2Fimages%2FS%2Fcompressed.photo.goodreads.com%2Fbooks%2F1635117934i%2F59444121.jpg",
                IsEnabled = false,
                RunFirstChapterOnly = false,
                Loop = 1500,
                TitleXPath = "//span[@class='chapter-title']",
                BodyXPath = "//div[@id='chapter-container']",
                NextButtonXPath = "//a[@class='button nextchap ']"
            });

            this.NovelSites.Add(new NovelSite
            {
                NovelIdentifier = "ChroniclesOfTheHeavenlyDemon",
                NovelName = "Chronicles of the Heavenly Demon",
                Author = "Il-Hwang",
                URL = "https://www.lightnovelworld.com/novel/chronicles-of-the-heavenly-demon-1672/chapter-1",
                CoverImageURL = "https://cdn.novelupdates.com/images/2021/02/Chronicles-of-the-Heavenly-Demon_1612825762.jpg",
                IsEnabled = false,
                RunFirstChapterOnly = false,
                Loop = 1000,
                TitleXPath = "//span[@class='chapter-title']",
                BodyXPath = "//div[@id='chapter-container']",
                NextButtonXPath = "//a[@class='button nextchap ']"
            });

            this.NovelSites.Add(new NovelSite
            {
                NovelIdentifier = "",
                NovelName = "",
                Author = "",
                URL = "",
                CoverImageURL = "",
                IsEnabled = false,
                RunFirstChapterOnly = false,
                Loop = 1000,
                TitleXPath = "",
                BodyXPath = "",
                NextButtonXPath = ""
            });

            this.NovelSites.Add(new NovelSite
            {
                NovelIdentifier = "Infinite Mage",
                NovelName = "Infinite Mage",
                Author = "김치우 (Kim ChiWoo)",
                URL = "https://wetriedtls.com/series/infinite-mage/chapter-1",
                CoverImageURL = "",
                IsEnabled = false,
                RunFirstChapterOnly = false,
                Loop = 1000,
                TitleXPath = "//div[@class='hidden lg:block lg:min-w-[240px]']/h1",
                BodyXPath = "//div[@id='reader-container']",
                NextButtonXPath = "//div[@class='flex flex-row gap-x-3 justify-center grow-0 px-4 py-3 rounded']/a"
            });

            this.NovelSites.Add(new NovelSite
            {
                NovelIdentifier = "MainCharRolePlayer",
                NovelName = "Is It Bad That the Main Character’s a Roleplayer?",
                Author = "해인설 (???)",
                URL = "https://reaperscans.com/series/is-it-bad-that-the-main-characters-a-roleplayer/chapter-1",
                CoverImageURL = "https://cdn.novelupdates.com/images/2024/06/Is-It-Bad-That-the-Main-Characters-a-Roleplayer.jpeg",
                IsEnabled = false,
                RunFirstChapterOnly = false,
                Loop = 1000,
                TitleXPath = "//div[@class='hidden lg:block lg:min-w-[240px]']/h1",
                BodyXPath = "//div[@id='reader-container']",
                NextButtonXPath = "//div[@class='flex flex-row gap-x-3 justify-center grow-0 px-4 py-3 rounded']/a"
            });

            this.NovelSites.Add(new NovelSite
            {
                NovelIdentifier = "AbsoluteRegression",
                NovelName = "Absolute Regression",
                Author = "Jang Young Hun",
                //URL = "https://fenrirealm.com/series/absolute-regression/800",
                URL = "https://fenrirealm.com/series/absolute-regression/1",
                IsEnabled = false,
                RunFirstChapterOnly = false,
                Loop = 992, // max NEW chapters per run; chapters 1-8 are already saved, so this stops at 1000
                // Old XPaths (fenrirealm layout before Nov 2026):
                //TitleXPath = "//*[@id=\"reader-area\"]/div/div[2]/div[1]/h2",
                //BodyXPath = "//*[@id=\"reader-area\"]/div/div[2]",
                //NextButtonXPath = "//*[@id=\"reader-area\"]/div/div[2]/div[6]/button[2]",
                TitleXPath = "//div[contains(@class,'chapter-view')]//h2",
                BodyXPath = "//div[starts-with(@id,'reader-area-')]",
                NextButtonXPath = "//button[normalize-space()='Next Chapter']",
                ExcludedSelectors = new string[]
                    {
                        "div[aria-hidden='true']", // Hides aria-hidden divs
                        ".ads-banner",             // Hides elements with class 'ads-banner'
                        "script",                  // Hides all script tags
                        "#comments"                // Hides the comments section container
                    },
                //StartingChapterNumber = 800
                StartingChapterNumber = 1,
                UploadToCalibre = true
            });

            this.NovelSites.Add(new NovelSite
            {
                NovelIdentifier = "The Youngest Son of the Eunhae Merchant",
                NovelName = "The Youngest Son of the Eunhae Merchant",
                Author = "Unknown",
                URL = "https://mattreadingtranslations.com/the-youngest-son-of-the-eunhae-merchant-group-chapter-1/",
                CoverImageURL = "",
                IsEnabled = false,
                RunFirstChapterOnly = false,
                Loop = 650,
                TitleXPath = "//h1[@class='entry-title']",
                BodyXPath = "//div[@class='entry-content']",
                NextButtonXPath = "//div[@class='nav-next']//a"
            });

            this.NovelSites.Add(new NovelSite
            {
                NovelIdentifier = "TheGeniusWarriorWhoRemembersEverything",
                NovelName = "The Genius Warrior Who Remembers Everything",
                Author = "Jeokseolmok",
                URL = "https://fenrirealm.com/series/the-genius-warrior-who-remembers-everything/1",
                IsEnabled = false,
                Loop = 500,
                TitleXPath = "//div[contains(@class,'chapter-view')]//h2",
                BodyXPath = "//div[starts-with(@id,'reader-area-')]",
                NextButtonXPath = "//button[normalize-space()='Next Chapter']",
                ExcludedSelectors = new string[]
                    {
                        "div[aria-hidden='true']", // Hides aria-hidden divs
                        ".ads-banner",             // Hides elements with class 'ads-banner'
                        "script",                  // Hides all script tags
                        "#comments"                // Hides the comments section container
                    },
                StartingChapterNumber = 1,
                RunFirstChapterOnly = false,
                UploadToCalibre = true
            });
            
            this.NovelSites.Add(new NovelSite
            {
                NovelIdentifier = "30YearsSinceThePrologue",
                NovelName = "30 Years Since the Prologue",
                Author = "IPPO",
                URL = "https://fenrirealm.com/series/30-years-since-the-prologue/1",
                IsEnabled = false,
                Loop = 170,
                TitleXPath = "//div[contains(@class,'chapter-view')]//h2",
                BodyXPath = "//div[starts-with(@id,'reader-area-')]",
                NextButtonXPath = "//button[normalize-space()='Next Chapter']",
                ExcludedSelectors = new string[]
                {
                    "div[aria-hidden='true']", // Hides aria-hidden divs
                    ".ads-banner",             // Hides elements with class 'ads-banner'
                    "script",                  // Hides all script tags
                    "#comments"                // Hides the comments section container
                },
                StartingChapterNumber = 1,
                RunFirstChapterOnly = false,
                UploadToCalibre = true
            });
        }
    }


}
