using GroceryBilling.Api.Data;
using GroceryBilling.Api.Services;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.EntityFrameworkCore;

var builder = WebApplication.CreateBuilder(args);

var dataFolder = AppContext.BaseDirectory;
var dbPath = Path.Combine(dataFolder, "grocery.db");
builder.Services.AddDbContext<AppDbContext>(options =>
    options.UseSqlite($"Data Source={dbPath}"));

// Token signing key: from config / environment, or generated once per installation (never in source code)
TokenService.Initialize(builder.Configuration, dataFolder);

// Backups: safe copies, restore checks, and one automatic backup per day
builder.Services.AddSingleton(sp => new BackupService(
    sp.GetRequiredService<IConfiguration>(), sp.GetRequiredService<ILogger<BackupService>>(), dbPath));
builder.Services.AddHostedService<AutoBackupService>();

builder.Services.AddControllers().AddJsonOptions(options =>
{
    // Serialize enums as strings in API responses (PaymentMode, PaymentStatus, etc.)
    options.JsonSerializerOptions.Converters.Add(new System.Text.Json.Serialization.JsonStringEnumConverter());

    // Sale <-> SaleItem have a circular reference (Sale.Items -> SaleItem.Sale -> ...).
    // Ignore cycles instead of crashing when serializing responses that include navigation properties.
    options.JsonSerializerOptions.ReferenceHandler = System.Text.Json.Serialization.ReferenceHandler.IgnoreCycles;
});
builder.Services
    .AddAuthentication(JwtBearerDefaults.AuthenticationScheme)
    .AddJwtBearer(o =>
    {
        o.MapInboundClaims = false; // keep claim names exactly as written ("role", "uid", ...)
        o.TokenValidationParameters = TokenService.GetValidationParameters();
    });

// Every endpoint requires a logged-in user unless it is explicitly marked [AllowAnonymous] (only /auth/login is).
builder.Services.AddAuthorization(o =>
{
    o.FallbackPolicy = new Microsoft.AspNetCore.Authorization.AuthorizationPolicyBuilder()
        .RequireAuthenticatedUser()
        .Build();
});

builder.Services.AddEndpointsApiExplorer();
builder.Services.AddSwaggerGen();

builder.Services.AddCors(options =>
{
    options.AddPolicy("AllowFrontend", policy =>
    {
        policy.AllowAnyOrigin()
              .AllowAnyMethod()
              .AllowAnyHeader()
              .WithExposedHeaders("Content-Disposition"); // lets the browser read the backup file name
    });
});

var app = builder.Build();

using (var scope = app.Services.CreateScope())
{
    var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
    db.Database.EnsureCreated();
}

if (app.Environment.IsDevelopment())
{
    app.UseSwagger();
    app.UseSwaggerUI();
}

app.UseCors("AllowFrontend");
app.UseAuthentication();

// A user still on the factory-default password may only change it (or log in again) until they do.
app.Use(async (context, next) =>
{
    var mustChange = context.User.FindFirst(TokenService.MustChangePasswordClaim)?.Value == "true";
    var path = context.Request.Path;
    if (mustChange
        && !path.StartsWithSegments("/api/auth/change-password", StringComparison.OrdinalIgnoreCase)
        && !path.StartsWithSegments("/api/auth/login", StringComparison.OrdinalIgnoreCase))
    {
        context.Response.StatusCode = StatusCodes.Status403Forbidden;
        await context.Response.WriteAsync("PasswordChangeRequired");
        return;
    }
    await next();
});

app.UseAuthorization();
app.MapControllers();

app.Run("http://localhost:5050");
