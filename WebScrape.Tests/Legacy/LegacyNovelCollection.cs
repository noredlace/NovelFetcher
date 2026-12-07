using WebScrape;


namespace WebScrape.Tests.Legacy
{
    /// <summary>
    /// FROZEN COPY of WebScrape.Core/NovelCollection.cs as it was before the novel list moved to config/novels.json
    /// (2026-12-07, phase 1d). Only used by MigrationTests to prove the JSON holds exactly the same novels. Don't edit
    /// to add novels: edit config/novels.json. Changes vs the original: class name, Site enum values written as the
    /// profile names, and site profiles are no longer applied in the constructor (MigrationTests does that).
    /// </summary>
    public class LegacyNovelCollection
    {
        public List<Novel> Novels = new List<Novel>();

        public LegacyNovelCollection() 
        {

            this.Novels.Add(new Novel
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

            this.Novels.Add(new Novel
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

            this.Novels.Add(new Novel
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

            this.Novels.Add(new Novel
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

            this.Novels.Add(new Novel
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

            this.Novels.Add(new Novel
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

            this.Novels.Add(new Novel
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

            this.Novels.Add(new Novel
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

            this.Novels.Add(new Novel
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

            this.Novels.Add(new Novel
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

            this.Novels.Add(new Novel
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

            this.Novels.Add(new Novel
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

            this.Novels.Add(new Novel
            {
                NovelIdentifier = "AbsoluteRegression",
                NovelName = "Absolute Regression",
                Author = "Jang Young Hun",
                //URL = "https://fenrirealm.com/series/absolute-regression/800",
                URL = "https://fenrirealm.com/series/absolute-regression/1",
                IsEnabled = false,
                RunFirstChapterOnly = false,
                Loop = 992, // max NEW chapters per run; chapters 1-8 are already saved, so this stops at 1000
                Site = "Fenrirealm", // XPaths, cleanup selectors (and the old pre-Nov-2026 XPaths) are in the site profile
                //StartingChapterNumber = 800
                StartingChapterNumber = 1,
                UploadToCalibre = true
            });

            this.Novels.Add(new Novel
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

            this.Novels.Add(new Novel
            {
                NovelIdentifier = "TheGeniusWarriorWhoRemembersEverything",
                NovelName = "The Genius Warrior Who Remembers Everything",
                Author = "Jeokseolmok",
                URL = "https://fenrirealm.com/series/the-genius-warrior-who-remembers-everything/1",
                IsEnabled = false,
                Loop = 500,
                Site = "Fenrirealm",
                StartingChapterNumber = 1,
                RunFirstChapterOnly = false,
                UploadToCalibre = true
            });
            
            this.Novels.Add(new Novel
            {
                NovelIdentifier = "30YearsSinceThePrologue",
                NovelName = "30 Years Since the Prologue",
                Author = "IPPO",
                URL = "https://fenrirealm.com/series/30-years-since-the-prologue/1",
                IsEnabled = false,
                Loop = 170,
                Site = "Fenrirealm",
                StartingChapterNumber = 1,
                RunFirstChapterOnly = false,
                UploadToCalibre = true
            });

            this.Novels.Add(new Novel
            {
                NovelIdentifier = "MagicAcademysGeniusBlinker",
                NovelName = "Magic Academy's Genius Blinker",
                Author = "Eunmilhi",
                // Chapter list: https://jadescrolls.com/novel/magic-academys-genius-blinker?tab=2&sort=desc
                URL = "https://jadescrolls.com/novel/magic-academys-genius-blinker/prologue",
                IsEnabled = true,
                RunFirstChapterOnly = false,
                Loop = 1000,
                Site = "JadeScrolls",
                StartingChapterNumber = 1, // the site numbers the prologue "Chapter 1 Prologue"
                UploadToCalibre = false,
                Summary = @"A character with extreme difficulty and the worst performance, Baek Yu-Seol was considered tr*sh in the game because he couldn’t use magic in a fantasy world where everyone else could.

However…

[Due to the wrong ending, 90% of Aether World has been destroyed.]

[Please reach the ‘True Ending.’]

Suddenly, those words echoed in my mind before I was transmigrated to the Aether World.

[You can use the skill ‘Flash’.]

“Why did I possess this character?”

Flash was the only magic skill I was given.

Surviving in Stella Academy where many genius mages ran rampant, I became the notorious Flash Mage."
            });
        }
    }


}
