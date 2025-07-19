
namespace WebScrape
{
    public class NovelSiteCollection
    {
        public List<NovelSite> NovelSites = new List<NovelSite>();

        public NovelSiteCollection() 
        {

            this.NovelSites.Add(new NovelSite
            {
                Novel = "Reaper",
                Author = "Unknown",
                URL = "https://hennoveltranslations.com/episodes/reaper-of-the-drifting-moon-chapter-461",
                CoverImageURL = "",
                IsEnabled = false,
                RunOnce = false,
                Loop = 600,
                TitleXPath = "//div[@class='single-episode-title']//h1",
                BodyXPath = "//div[@class='episode-content']",
                NextButtonXPath = "//div[@class='next-episode']//a"
            });

            this.NovelSites.Add(new NovelSite
            {
                Novel = "LoneSF",
                Author = "Unknown",
                URL = "https://genesistudio.com/viewer/723",
                CoverImageURL = "",
                IsEnabled = false,
                RunOnce = false,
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
                Novel = "MonstruousGenius",
                Author = "Unknown",
                URL = "https://woopread.com/series/i-was-mistaken-as-a-monstrous-genius-actor/chapter-1",
                CoverImageURL = "",
                IsEnabled = false,
                RunOnce = false,
                Loop = 500,
                TitleXPath = "//input[@id=\"wp-manga-current-chap\"]",
                BodyXPath = "//div[@class=\"reading-content\"]",
                NextButtonXPath = "//div[@class=\"nav-next \"]//a"
            });

            this.NovelSites.Add(new NovelSite
            {
                Novel = "MonstruousGenius2",
                Author = "Unknown",
                URL = "https://novelmx.com/manga/i-was-mistaken-as-a-monstrous-genius-actor/chapter-1/",
                CoverImageURL = "",
                IsEnabled = false,
                RunOnce = false,
                Loop = 500,
                TitleXPath = "//h1[@id='chapter-heading']",
                BodyXPath = "//div[@class='reading-content']",
                NextButtonXPath = "//div[@class='nav-next ']//a"
            });

            this.NovelSites.Add(new NovelSite
            {
                Novel = "AcademyWeaponReplicator",
                Author = "Unknown",
                URL = "https://www.dreambigtl.com/2024/02/awr-chapter-0-prologue.html",
                CoverImageURL = "",
                IsEnabled = false,
                RunOnce = false,
                Loop = 300,
                TitleXPath = "//h1[@class=\"entry-title\"]",
                BodyXPath = "//div[@id=\"post-body\"]",
                NextButtonXPath = "//a[text() = \"Next Chapter\"]"
            });

            this.NovelSites.Add(new NovelSite
            {
                Novel = "IronBloodSwordHound",
                Author = "Unknown",
                URL = "https://www.lightnovelworld.com/novel/the-return-of-the-iron-blood-sword-hound-1656/chapter-1",
                CoverImageURL = "https://cdn.novelupdates.com/images/2022/02/The-return-of-the-IronBlood-Sword-Hound.jpeg",
                IsEnabled = false,
                RunOnce = false,
                Loop = 1000,
                TitleXPath = "//span[@class='chapter-title']",
                BodyXPath = "//div[@id='chapter-container']",
                NextButtonXPath = "//a[@class='button nextchap ']"
            });

            this.NovelSites.Add(new NovelSite
            {
                Novel = "RegressorsTale",
                Author = "엄청난 (Tremendous)",
                URL = "https://wetriedtls.com/series/a-regressors-tale-of-cultivation/chapter-1",
                CoverImageURL = "https://cdn.novelupdates.com/images/2023/12/A-Regressors-Tale-of-Cultivation.jpg",
                IsEnabled = false,
                RunOnce = false,
                Loop = 1000,
                TitleXPath = "//div[@class='hidden lg:block lg:min-w-[240px]']/h1",
                BodyXPath = "//div[@id='reader-container']",
                NextButtonXPath = "//div[@class='flex flex-row gap-x-3 justify-center grow-0 px-4 py-3 rounded']/a"
            });

            this.NovelSites.Add(new NovelSite
            {
                Novel = "",
                Author = "",
                URL = "",
                CoverImageURL = "",
                IsEnabled = false,
                RunOnce = false,
                Loop = 1000,
                TitleXPath = "",
                BodyXPath = "",
                NextButtonXPath = ""
            });

            this.NovelSites.Add(new NovelSite
            {
                Novel = "I Became A Flashing Genius At The Magic Academy",
                Author = "은밀히",
                URL = "https://inoveltranslation.com/chapters/fad261f2-c766-4172-976d-cce6c23202cb",
                CoverImageURL = null,
                IsEnabled = false,
                RunOnce = false,
                Loop = 1000,
                TitleXPath = "/html/body/main/header/h1",
                BodyXPath = "/html/body/main/section[2]",
                NextButtonXPath = "/html/body/main/section[1]/section[1]/button[2]"
            });

            this.NovelSites.Add(new NovelSite
            {
                Novel = "Absolute Regression",
                Author = "Jang Young Hun",
                URL = "https://fenrirealm.com/series/absolute-regression/chapter-1",
                CoverImageURL = null,
                IsEnabled = false,
                RunOnce = false,
                Loop = 1000,
                TitleXPath = "/html/body/div/div[1]/div[2]/div[1]/div/div/h1",
                BodyXPath = "//*[@id=\"reader-area\"]",
                NextButtonXPath = "/html/body/div/div[1]/div[2]/div[2]/div[5]/div/div[2]/button[3]"
            });

            this.NovelSites.Add(new NovelSite
            {
                Novel = "The Legendary Hero is an Academy Honors Student",
                Author = "---",
                URL = "https://reaperscans.com/series/the-legendary-hero-is-an-academy-honors-student/chapter-0",
                CoverImageURL = null,
                IsEnabled = false,
                RunOnce = false,
                Loop = 360,
                TitleXPath = "//div[@class='hidden lg:block lg:min-w-[240px]']/h1",
                BodyXPath = "//div[@id='reader-container']",
                NextButtonXPath = "//div[@class='flex flex-row gap-x-3 justify-center grow-0 px-4 py-3 rounded']/a"
            });

            this.NovelSites.Add(new NovelSite
            {
                Novel = "Beyond the Timescape",
                Author = "Er Gen",
                URL = "https://novelfire.net/book/beyond-the-timescape/chapter-1",
                CoverImageURL = null,
                IsEnabled = true,
                RunOnce = false,
                Loop = 1500,
                TitleXPath = "//span[@class='chapter-title']",
                BodyXPath = "//div[@id='content']",
                NextButtonXPath = "//a[@class='button nextchap ']",
                PopupXPath = "//span[@class='modal_close']"
            });
        }
    }


}
