namespace GroceryBilling.Api.Services
{
    /// <summary>
    /// Takes one automatic backup per day: at startup if today's is missing, then checks every hour
    /// (so a PC left running overnight still gets the next day's backup).
    /// </summary>
    public class AutoBackupService : BackgroundService
    {
        private readonly BackupService _backups;
        private readonly ILogger<AutoBackupService> _log;

        public AutoBackupService(BackupService backups, ILogger<AutoBackupService> log)
        {
            _backups = backups;
            _log = log;
        }

        protected override async Task ExecuteAsync(CancellationToken stoppingToken)
        {
            while (!stoppingToken.IsCancellationRequested)
            {
                try
                {
                    _backups.EnsureTodaysAutoBackup();
                }
                catch (Exception ex)
                {
                    // e.g. the USB drive set as the backup folder is unplugged — keep the shop running
                    _log.LogError(ex, "Automatic backup to {Folder} failed", _backups.BackupFolder);
                }

                try { await Task.Delay(TimeSpan.FromHours(1), stoppingToken); }
                catch (TaskCanceledException) { break; }
            }
        }
    }
}
