using Microsoft.AspNetCore.DataProtection;

namespace WebScrape
{
    /// <summary>
    /// Encrypts the Calibre password for the database with ASP.NET Data Protection (part of the framework), ADR 0010. The
    /// keys live in the data folder (novels/keys/, /data/keys in Docker), so the CLI and the web UI share them and they
    /// move with the database. Lose the keys and the saved password must be set again (everything else is unaffected).
    /// Claude must not read the keys folder or decrypt the password.
    /// </summary>
    public sealed class SecretProtector : ISecretProtector
    {
        public const string KeysFolderName = "keys";
        private const string Purpose = "WebScrape.CalibrePassword.v1";

        private readonly IDataProtector _protector;

        public SecretProtector(string keysDirectory)
        {
            Directory.CreateDirectory(keysDirectory);
            var provider = DataProtectionProvider.Create(new DirectoryInfo(keysDirectory), options => options.SetApplicationName("WebScrape"));
            _protector = provider.CreateProtector(Purpose);
        }

        public static string KeysDirectory => Path.Combine(NovelStore.RootDirectory, KeysFolderName);

        public static SecretProtector ForApp() => new(KeysDirectory);

        public string Protect(string plainText) => _protector.Protect(plainText);

        public string Unprotect(string protectedText) => _protector.Unprotect(protectedText);
    }
}
