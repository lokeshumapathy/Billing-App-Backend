using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace GroceryBilling.Api.Controllers
{
    [Authorize(Roles = "Admin")]
    [ApiController]
    [Route("api/[controller]")]
    public class BackupController : ControllerBase
    {
        // Downloads the current database file as-is. Recommend the shop owner
        // does this at end-of-day and saves it somewhere safe (USB drive, cloud folder).
        [HttpGet("download")]
        public IActionResult DownloadBackup()
        {
            var dbPath = Path.Combine(AppContext.BaseDirectory, "grocery.db");
            if (!System.IO.File.Exists(dbPath))
                return NotFound("Database file not found.");

            // Copy to a temp file first so we don't hold a lock on the live db while streaming it
            var tempPath = Path.Combine(Path.GetTempPath(), $"grocery-backup-{DateTime.Now:yyyyMMdd-HHmmss}.db");
            System.IO.File.Copy(dbPath, tempPath, overwrite: true);

            var bytes = System.IO.File.ReadAllBytes(tempPath);
            System.IO.File.Delete(tempPath);

            var fileName = $"grocery-backup-{DateTime.Now:yyyy-MM-dd_HH-mm}.db";
            return File(bytes, "application/octet-stream", fileName);
        }

        // Replaces the live database with an uploaded backup file.
        // IMPORTANT: closes pooled SQLite connections first so the file isn't locked;
        // the app should be restarted right after restoring to ensure a clean reconnect.
        [HttpPost("restore")]
        [RequestSizeLimit(100_000_000)]
        public async Task<IActionResult> RestoreBackup(IFormFile file)
        {
            if (file == null || file.Length == 0)
                return BadRequest("No file uploaded.");

            if (!file.FileName.EndsWith(".db", StringComparison.OrdinalIgnoreCase))
                return BadRequest("Please upload a .db backup file created by this app's 'Download Backup' feature.");

            var dbPath = Path.Combine(AppContext.BaseDirectory, "grocery.db");

            // Release any pooled connections EF Core is holding on the current db file
            Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools();

            using (var stream = new FileStream(dbPath, FileMode.Create, FileAccess.Write))
            {
                await file.CopyToAsync(stream);
            }

            return Ok(new { message = "Database restored successfully. Please restart the backend application now." });
        }
    }
}
