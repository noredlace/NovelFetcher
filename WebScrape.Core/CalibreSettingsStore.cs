namespace WebScrape
{
    /// <summary>
    /// Encrypts and decrypts secrets (the Calibre password) for storing. The web project provides it with ASP.NET Data
    /// Protection (keys in the data folder's keys/ folder); tests use a fake. Core never sees the keys.
    /// </summary>
    public interface ISecretProtector
    {
        string Protect(string plainText);
        string Unprotect(string protectedText);
    }

    /// <summary>The Calibre connection as saved in the database, without the password (only whether one is set).</summary>
    public sealed record StoredCalibreSettings(string ServerUrl, string Library, string Username, bool HasPassword, string CalibredbPath);

    /// <summary>
    /// The Calibre connection saved from the Settings page, in the database's calibre_settings table (one row), ADR 0010.
    /// The password is stored encrypted and never returned to the UI: Read gives only whether one is set; Load (for the
    /// app's own calibredb calls) decrypts it. Environment variables still win over these (CalibreSettings.Load).
    /// Claude must not query this table or decrypt the password.
    /// </summary>
    public static class CalibreSettingsStore
    {
        /// <summary>What the Settings page shows; null if nothing was saved yet.</summary>
        public static StoredCalibreSettings? Read(AppDatabase db)
        {
            var row = ReadRow(db);
            return row == null ? null : new StoredCalibreSettings(row.Value.ServerUrl, row.Value.Library, row.Value.Username, row.Value.ProtectedPassword.Length > 0, row.Value.CalibredbPath);
        }

        /// <summary>
        /// The saved connection with the password decrypted, for the app's calibredb calls only; null if nothing was
        /// saved. Empty fields stay empty (CalibreSettings.Resolve fills in env vars and defaults).
        /// </summary>
        public static CalibreSettings? Load(AppDatabase db, ISecretProtector protector)
        {
            var row = ReadRow(db);
            if (row == null) { return null; }
            var (serverUrl, library, username, protectedPassword, calibredbPath) = row.Value;
            string password;
            try { password = protectedPassword.Length == 0 ? "" : protector.Unprotect(protectedPassword); }
            catch (Exception ex) when (ex is System.Security.Cryptography.CryptographicException or FormatException)
            {
                // E.g. the keys folder was lost or replaced: the password can't be read anymore; set it again.
                throw new InvalidOperationException("The saved Calibre password can't be decrypted (were the keys in the data folder replaced?). Set it again on the Settings page.", ex);
            }
            return new CalibreSettings(serverUrl, library, username, password, calibredbPath);
        }

        /// <summary>
        /// Save the connection. `newPassword`: null keeps the saved one, "" or a value replaces it (encrypted); `clearPassword`
        /// removes it. Text fields are saved as given (trimmed); an empty one means "use the env var or the default".
        /// </summary>
        public static void Save(AppDatabase db, ISecretProtector protector, string serverUrl, string library, string username,
            string calibredbPath, string? newPassword, bool clearPassword = false)
        {
            var current = ReadRow(db);
            var protectedPassword = clearPassword ? ""
                : newPassword is { Length: > 0 } ? protector.Protect(newPassword)
                : current?.ProtectedPassword ?? "";
            WriteRow(db, serverUrl.Trim(), library.Trim(), username.Trim(), protectedPassword, calibredbPath.Trim());
        }

        /// <summary>One-time import of an old config file's values (already parsed), encrypting the password.</summary>
        internal static void Import(AppDatabase db, ISecretProtector protector, CalibreSettings fromFile) =>
            WriteRow(db, fromFile.ServerUrl, fromFile.Library, fromFile.Username,
                fromFile.Password.Length > 0 ? protector.Protect(fromFile.Password) : "", fromFile.CalibredbPath);

        internal static bool HasRow(AppDatabase db) => ReadRow(db) != null;

        private static (string ServerUrl, string Library, string Username, string ProtectedPassword, string CalibredbPath)? ReadRow(AppDatabase db)
        {
            using var connection = db.Open();
            using var command = connection.CreateCommand();
            command.CommandText = $"SELECT server_url, library, username, password_protected, calibredb_path FROM {AppDatabase.CalibreTable} WHERE id = 1;";
            using var reader = command.ExecuteReader();
            if (!reader.Read()) { return null; }
            return (reader.GetString(0), reader.GetString(1), reader.GetString(2), reader.GetString(3), reader.GetString(4));
        }

        private static void WriteRow(AppDatabase db, string serverUrl, string library, string username, string protectedPassword, string calibredbPath)
        {
            using var connection = db.Open();
            using var command = connection.CreateCommand();
            command.CommandText = $"""
                INSERT INTO {AppDatabase.CalibreTable} (id, server_url, library, username, password_protected, calibredb_path)
                VALUES (1, $server, $library, $user, $password, $calibredb)
                ON CONFLICT(id) DO UPDATE SET server_url = excluded.server_url, library = excluded.library, username = excluded.username,
                    password_protected = excluded.password_protected, calibredb_path = excluded.calibredb_path;
                """;
            command.Parameters.AddWithValue("$server", serverUrl);
            command.Parameters.AddWithValue("$library", library);
            command.Parameters.AddWithValue("$user", username);
            command.Parameters.AddWithValue("$password", protectedPassword);
            command.Parameters.AddWithValue("$calibredb", calibredbPath);
            command.ExecuteNonQuery();
        }
    }
}
