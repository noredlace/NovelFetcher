using Microsoft.Data.Sqlite;

namespace WebScrape
{
    /// <summary>
    /// The app's SQLite database in the data folder (novels/webscrape.db, /data/webscrape.db in Docker), ADR 0010:
    /// your novels, your own sites, overrides of stock sites, settings, the Calibre connection and each novel's last
    /// result. Most rows hold an entry as JSON (the same shape the old files had) under a key, so adding a field needs no
    /// schema change. Progress (state.json), chapters, EPUBs and logs stay files.
    /// </summary>
    public sealed class AppDatabase
    {
        public const string FileName = "webscrape.db";
        public const int SchemaVersion = 1;

        // Table names. calibre_settings holds the Calibre login (password encrypted); Claude doesn't query it.
        public const string Novels = "novels";
        public const string Sites = "sites";
        public const string SiteOverrides = "site_overrides";
        public const string Settings = "settings";
        public const string RunResults = "run_results";
        internal const string CalibreTable = "calibre_settings";

        private static readonly string[] KeyedTables = { Novels, Sites, SiteOverrides, Settings, RunResults };

        private readonly string _connectionString;

        public string Path { get; }

        public AppDatabase(string path)
        {
            Path = System.IO.Path.GetFullPath(path);
            // No pooling: every call opens and closes its own connection, so the file is never held open between calls
            // (tests delete their folders; Windows refuses to delete an open file).
            _connectionString = new SqliteConnectionStringBuilder { DataSource = Path, Pooling = false, DefaultTimeout = 30 }.ToString();
        }

        public static string DefaultPath => System.IO.Path.Combine(NovelStore.RootDirectory, FileName);

        /// <summary>Open (creating the file and tables if needed). WAL lets the CLI and the UI use it at the same time.</summary>
        public SqliteConnection Open()
        {
            Directory.CreateDirectory(System.IO.Path.GetDirectoryName(Path)!);
            var connection = new SqliteConnection(_connectionString);
            connection.Open();
            Execute(connection, "PRAGMA journal_mode = WAL; PRAGMA busy_timeout = 5000;");
            return connection;
        }

        /// <summary>Create the tables if they don't exist and record the schema version. Safe to call every start.</summary>
        public void EnsureCreated()
        {
            using var connection = Open();
            using var transaction = connection.BeginTransaction();
            Execute(connection, "CREATE TABLE IF NOT EXISTS meta (key TEXT PRIMARY KEY, value TEXT NOT NULL);", transaction);
            Execute(connection, $"CREATE TABLE IF NOT EXISTS {Novels} (key TEXT PRIMARY KEY COLLATE NOCASE, sort INTEGER NOT NULL, json TEXT NOT NULL);", transaction);
            foreach (var table in new[] { Sites, SiteOverrides, Settings, RunResults })
            {
                Execute(connection, $"CREATE TABLE IF NOT EXISTS {table} (key TEXT PRIMARY KEY COLLATE NOCASE, sort INTEGER NOT NULL DEFAULT 0, json TEXT NOT NULL);", transaction);
            }
            Execute(connection, $"""
                CREATE TABLE IF NOT EXISTS {CalibreTable} (
                    id INTEGER PRIMARY KEY CHECK (id = 1),
                    server_url TEXT NOT NULL DEFAULT '',
                    library TEXT NOT NULL DEFAULT '',
                    username TEXT NOT NULL DEFAULT '',
                    password_protected TEXT NOT NULL DEFAULT '',
                    calibredb_path TEXT NOT NULL DEFAULT '');
                """, transaction);
            var version = GetMeta(connection, "schema_version", transaction);
            if (version == null) { SetMeta(connection, "schema_version", SchemaVersion.ToString(), transaction); }
            else if (int.Parse(version) > SchemaVersion)
            {
                throw new InvalidOperationException($"{Path} was made by a newer version of the app (schema {version}); update the app.");
            }
            transaction.Commit();
        }

        public string? GetMeta(string key)
        {
            using var connection = Open();
            return GetMeta(connection, key, null);
        }

        public void SetMeta(string key, string value)
        {
            using var connection = Open();
            SetMeta(connection, key, value, null);
        }

        /// <summary>Every row of a keyed table as (key, json), in sort order then key.</summary>
        public List<(string Key, string Json)> All(string table)
        {
            CheckTable(table);
            using var connection = Open();
            using var command = connection.CreateCommand();
            command.CommandText = $"SELECT key, json FROM {table} ORDER BY sort, key;";
            using var reader = command.ExecuteReader();
            var rows = new List<(string, string)>();
            while (reader.Read()) { rows.Add((reader.GetString(0), reader.GetString(1))); }
            return rows;
        }

        /// <summary>One row's JSON, matching the key case-insensitively; null if there's none.</summary>
        public string? Get(string table, string key)
        {
            CheckTable(table);
            using var connection = Open();
            using var command = connection.CreateCommand();
            command.CommandText = $"SELECT json FROM {table} WHERE key = $key;";
            command.Parameters.AddWithValue("$key", key);
            return command.ExecuteScalar() as string;
        }

        /// <summary>
        /// Insert or replace a row. A new row goes last (sort = max + 1) unless `sort` is given; an existing row keeps its
        /// place and the key's original spelling.
        /// </summary>
        public void Put(string table, string key, string json, int? sort = null)
        {
            CheckTable(table);
            using var connection = Open();
            Put(connection, null, table, key, json, sort);
        }

        /// <summary>Several writes in one transaction (all or nothing).</summary>
        public void InTransaction(Action<SqliteConnection, SqliteTransaction> work)
        {
            using var connection = Open();
            using var transaction = connection.BeginTransaction();
            work(connection, transaction);
            transaction.Commit();
        }

        internal static void Put(SqliteConnection connection, SqliteTransaction? transaction, string table, string key, string json, int? sort = null)
        {
            CheckTable(table);
            using var command = connection.CreateCommand();
            command.Transaction = transaction;
            command.CommandText = $"""
                INSERT INTO {table} (key, sort, json)
                VALUES ($key, COALESCE($sort, (SELECT COALESCE(MAX(sort), 0) + 1 FROM {table})), $json)
                ON CONFLICT(key) DO UPDATE SET json = excluded.json, sort = COALESCE($sort, sort);
                """;
            command.Parameters.AddWithValue("$key", key);
            command.Parameters.AddWithValue("$sort", (object?)sort ?? DBNull.Value);
            command.Parameters.AddWithValue("$json", json);
            command.ExecuteNonQuery();
        }

        public bool Delete(string table, string key)
        {
            CheckTable(table);
            using var connection = Open();
            return Delete(connection, null, table, key);
        }

        internal static bool Delete(SqliteConnection connection, SqliteTransaction? transaction, string table, string key)
        {
            CheckTable(table);
            using var command = connection.CreateCommand();
            command.Transaction = transaction;
            command.CommandText = $"DELETE FROM {table} WHERE key = $key;";
            command.Parameters.AddWithValue("$key", key);
            return command.ExecuteNonQuery() > 0;
        }

        public int Count(string table)
        {
            CheckTable(table);
            using var connection = Open();
            using var command = connection.CreateCommand();
            command.CommandText = $"SELECT COUNT(*) FROM {table};";
            return Convert.ToInt32(command.ExecuteScalar());
        }

        /// <summary>A consistent copy of the database (SQLite's backup API, fine while it's in use), e.g. webscrape.db.bak at startup.</summary>
        public void BackupTo(string path)
        {
            using var source = Open();
            var temp = path + ".tmp";
            if (File.Exists(temp)) { File.Delete(temp); }
            using (var target = new SqliteConnection(new SqliteConnectionStringBuilder { DataSource = temp, Pooling = false }.ToString()))
            {
                target.Open();
                source.BackupDatabase(target);
            }
            File.Move(temp, path, overwrite: true);
        }

        internal static void Execute(SqliteConnection connection, string sql, SqliteTransaction? transaction = null)
        {
            using var command = connection.CreateCommand();
            command.Transaction = transaction;
            command.CommandText = sql;
            command.ExecuteNonQuery();
        }

        private static string? GetMeta(SqliteConnection connection, string key, SqliteTransaction? transaction)
        {
            using var command = connection.CreateCommand();
            command.Transaction = transaction;
            command.CommandText = "SELECT value FROM meta WHERE key = $key;";
            command.Parameters.AddWithValue("$key", key);
            return command.ExecuteScalar() as string;
        }

        internal static void SetMeta(SqliteConnection connection, string key, string value, SqliteTransaction? transaction)
        {
            using var command = connection.CreateCommand();
            command.Transaction = transaction;
            command.CommandText = "INSERT INTO meta (key, value) VALUES ($key, $value) ON CONFLICT(key) DO UPDATE SET value = excluded.value;";
            command.Parameters.AddWithValue("$key", key);
            command.Parameters.AddWithValue("$value", value);
            command.ExecuteNonQuery();
        }

        /// <summary>Table names go into SQL text, so only the known ones are allowed.</summary>
        private static void CheckTable(string table)
        {
            if (!KeyedTables.Contains(table)) { throw new ArgumentException($"Unknown table '{table}'.", nameof(table)); }
        }
    }
}
