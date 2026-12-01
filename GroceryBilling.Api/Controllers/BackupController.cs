using GroceryBilling.Api.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace GroceryBilling.Api.Controllers
{
    [Authorize(Roles = "Admin")]
    [ApiController]
    [Route("api/[controller]")]
    public class BackupController : ControllerBase
    {
        private readonly BackupService _backups;
        public BackupController(BackupService backups) => _backups = backups;

        // Where automatic backups go and when the last one was made
        [HttpGet("status")]
        public IActionResult Status() => Ok(_backups.GetStatus());

        // Downloads a consistent copy of the current database. Recommend the shop owner
        // also does this now and then and keeps it somewhere off the shop PC (USB drive, cloud folder).
        [HttpGet("download")]
        public IActionResult DownloadBackup()
        {
            if (!System.IO.File.Exists(_backups.DbPath))
                return NotFound("Database file not found.");

            var tempPath = Path.Combine(Path.GetTempPath(), $"grocery-backup-{Guid.NewGuid():N}.db");
            try
            {
                _backups.CopyLiveDatabaseTo(tempPath);
                var bytes = System.IO.File.ReadAllBytes(tempPath);
                var fileName = $"grocery-backup-{DateTime.Now:yyyy-MM-dd_HH-mm}.db";
                return File(bytes, "application/octet-stream", fileName);
            }
            finally
            {
                if (System.IO.File.Exists(tempPath)) System.IO.File.Delete(tempPath);
            }
        }

        // Replaces the live database with an uploaded backup file — but only after checking the file is
        // a real, undamaged backup from this app, and after saving a copy of the current data.
        [HttpPost("restore")]
        [RequestSizeLimit(100_000_000)]
        public async Task<IActionResult> RestoreBackup(IFormFile file)
        {
            if (file == null || file.Length == 0)
                return BadRequest("No file uploaded.");

            if (!file.FileName.EndsWith(".db", StringComparison.OrdinalIgnoreCase))
                return BadRequest("Please upload a .db backup file created by this app's 'Download Backup' feature.");

            var uploadPath = Path.Combine(Path.GetTempPath(), $"grocery-restore-{Guid.NewGuid():N}.db");
            try
            {
                await using (var stream = new FileStream(uploadPath, FileMode.CreateNew, FileAccess.Write))
                {
                    await file.CopyToAsync(stream);
                }

                var problem = BackupService.ValidateBackupFile(uploadPath);
                if (problem != null) return BadRequest(problem);

                var safetyCopy = _backups.Restore(uploadPath);
                return Ok(new
                {
                    message = "Database restored successfully. Please sign in again.",
                    previousDataSavedTo = safetyCopy
                });
            }
            finally
            {
                Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools();
                if (System.IO.File.Exists(uploadPath)) System.IO.File.Delete(uploadPath);
            }
        }
    }
}
