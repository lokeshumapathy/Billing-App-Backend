using System.Globalization;
using Microsoft.Data.Sqlite;

namespace GroceryBilling.Api.Services
{
    /// <summary>
    /// Makes, checks and restores copies of the shop database.
    /// Copies are taken with SQLite's online backup API, so they are consistent even while the app is in use.
    /// </summary>
    public class BackupService
    {
        public const string AutoPrefix = "auto-";
        public const string PreRestorePrefix = "pre-restore-";

        // Tables a real backup from this app must contain
        private static readonly string[] RequiredTables =
            { "Products", "Customers", "Sales", "SaleItems", "Payments", "HeldBills", "Users" };

        private static readonly byte[] SqliteHeader = "SQLite format 3\0"u8.ToArray();

        private readonly ILogger<BackupService> _log;

        public string DbPath { get; }
        public string BackupFolder { get; }
        public int KeepAutoBackups { get; }

        public BackupService(IConfiguration config, ILogger<BackupService> log, string dbPath)
        {
            _log = log;
            DbPath = dbPath;

            // Backup:Folder can point at a USB drive or a synced cloud folder (e.g. "D:\\ShopBackups").
            var folder = config["Backup:Folder"];
            BackupFolder = string.IsNullOrWhiteSpace(folder)
                ? Path.Combine(Path.GetDirectoryName(dbPath)!, "backups")
                : folder;
            KeepAutoBackups = int.TryParse(config["Backup:KeepDays"], out var keep) && keep > 0 ? keep : 30;
        }

        /// <summary>Copies the live database to <paramref name="destinationPath"/>.</summary>
        public void CopyLiveDatabaseTo(string destinationPath)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(destinationPath)!);
            using var source = new SqliteConnection($"Data Source={DbPath};Mode=ReadOnly;Pooling=False");
            using var destination = new SqliteConnection($"Data Source={destinationPath};Pooling=False");
            source.Open();
            destination.Open();
            source.BackupDatabase(destination);
        }

        /// <summary>Creates a named backup in the backup folder and returns its full path.</summary>
        public string CreateBackup(string fileNameWithoutExtension)
        {
            var path = Path.Combine(BackupFolder, fileNameWithoutExtension + ".db");
            CopyLiveDatabaseTo(path);
            return path;
        }

        public string AutoBackupPathFor(DateTime localDate) =>
            Path.Combine(BackupFolder, $"{AutoPrefix}{localDate:yyyy-MM-dd}.db");

        /// <summary>Makes today's automatic backup if it does not exist yet, then removes old ones.</summary>
        public bool EnsureTodaysAutoBackup()
        {
            var path = AutoBackupPathFor(DateTime.Now);
            if (File.Exists(path)) return false;

            // Write to a temp name first so a half-written file is never mistaken for a good backup
            var temp = path + ".tmp";
            CopyLiveDatabaseTo(temp);
            File.Move(temp, path, overwrite: true);
            _log.LogInformation("Automatic backup written to {Path}", path);

            PruneAutoBackups();
            return true;
        }

        public void PruneAutoBackups()
        {
            if (!Directory.Exists(BackupFolder)) return;
            var old = Directory.GetFiles(BackupFolder, AutoPrefix + "*.db")
                .OrderByDescending(f => f, StringComparer.Ordinal) // names sort by date
                .Skip(KeepAutoBackups);
            foreach (var file in old)
            {
                try { File.Delete(file); }
                catch (Exception ex) { _log.LogWarning(ex, "Could not delete old backup {File}", file); }
            }
        }

        public object GetStatus()
        {
            var autos = Directory.Exists(BackupFolder)
                ? Directory.GetFiles(BackupFolder, AutoPrefix + "*.db").OrderByDescending(f => f, StringComparer.Ordinal).ToList()
                : new List<string>();

            DateTime? lastAutoBackupDate = null;
            if (autos.Count > 0)
            {
                var datePart = Path.GetFileNameWithoutExtension(autos[0])[AutoPrefix.Length..];
                if (DateTime.TryParseExact(datePart, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var d))
                    lastAutoBackupDate = d;
            }

            return new
            {
                BackupFolder,
                KeepDays = KeepAutoBackups,
                AutoBackupCount = autos.Count,
                LastAutoBackupDate = lastAutoBackupDate?.ToString("yyyy-MM-dd")
            };
        }

        /// <summary>
        /// Checks that <paramref name="path"/> is an intact SQLite database made by this app.
        /// Returns an error message, or null if the file is a usable backup.
        /// </summary>
        public static string? ValidateBackupFile(string path)
        {
            var header = new byte[SqliteHeader.Length];
            using (var fs = File.OpenRead(path))
            {
                if (fs.Read(header, 0, header.Length) != header.Length || !header.SequenceEqual(SqliteHeader))
                    return "This file is not a database backup.";
            }

            try
            {
                using var conn = new SqliteConnection($"Data Source={path};Mode=ReadOnly;Pooling=False");
                conn.Open();

                using (var check = conn.CreateCommand())
                {
                    check.CommandText = "PRAGMA integrity_check;";
                    var result = check.ExecuteScalar() as string;
                    if (!string.Equals(result, "ok", StringComparison.OrdinalIgnoreCase))
                        return "This backup file is damaged and cannot be restored.";
                }

                var tables = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                using (var cmd = conn.CreateCommand())
                {
                    cmd.CommandText = "SELECT name FROM sqlite_master WHERE type = 'table';";
                    using var reader = cmd.ExecuteReader();
                    while (reader.Read()) tables.Add(reader.GetString(0));
                }
                var missing = RequiredTables.Where(t => !tables.Contains(t)).ToList();
                if (missing.Count > 0)
                    return "This file is not a backup from this billing app (missing: " + string.Join(", ", missing) + ").";

                // Restoring a backup with no working admin would lock the owner out of Settings for good
                using (var admins = conn.CreateCommand())
                {
                    // Roles are stored as numbers (UserRole.Admin = 0)
                    admins.CommandText = $"SELECT COUNT(*) FROM Users WHERE IsActive = 1 AND Role = {(int)Models.UserRole.Admin};";
                    var count = Convert.ToInt64(admins.ExecuteScalar());
                    if (count == 0)
                        return "This backup has no active admin login, so restoring it would lock you out.";
                }
            }
            catch (SqliteException)
            {
                return "This file could not be opened as a database backup.";
            }

            return null;
        }

        /// <summary>
        /// Replaces the live database with the contents of <paramref name="backupPath"/>.
        /// A copy of the current data is saved first; its path is returned.
        /// </summary>
        public string Restore(string backupPath)
        {
            var safetyCopy = CreateBackup($"{PreRestorePrefix}{DateTime.Now:yyyy-MM-dd_HH-mm-ss}");

            SqliteConnection.ClearAllPools();
            using (var source = new SqliteConnection($"Data Source={backupPath};Mode=ReadOnly;Pooling=False"))
            using (var live = new SqliteConnection($"Data Source={DbPath};Pooling=False"))
            {
                source.Open();
                live.Open();
                // Page-by-page copy into the live file: no need to delete or overwrite the file while it is open
                source.BackupDatabase(live);
            }
            SqliteConnection.ClearAllPools();

            _log.LogWarning("Database restored from uploaded backup. Previous data saved to {Path}", safetyCopy);
            return safetyCopy;
        }
    }
}
