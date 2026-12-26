using Microsoft.AspNetCore.Components;using Microsoft.AspNetCore.Components.Web;using EventHorizon.src.Memory;using Microsoft.AspNetCore.Server.Kestrel.Core;using EventHorizon.src.TimeLine;using EventHorizon.src.Util;using EventHorizon.src.Events;
using EventHorizon.Services;using Microsoft.EntityFrameworkCore;

var builder = WebApplication.CreateBuilder(args);



builder.Services.AddRazorPages();
builder.Services.AddServerSideBlazor();
builder.Services.AddHttpClient();
builder.Services.AddDbContext<AppDbContext>(options =>
    options.UseSqlite("Data Source=data/app.db"));
builder.Services.AddSingleton<MemoryController>();
builder.Services.AddSingleton<SettingsManager>();
builder.Services.AddSingleton<EventManager>();
builder.Services.AddSingleton<TimeLineController>();
builder.Services.AddHostedService<TimeLineBackgroundService>();
builder.Services.AddSingleton<LocalizationService>();
builder.Services.AddScoped<I18nHelper>();

builder.WebHost.ConfigureKestrel(options =>
{
    // HTTP Binding
    options.ListenAnyIP(80);


    //// HTTPS Binding
    //options.ListenAnyIP(443, listenOptions =>
    //{
    //    listenOptions.UseHttps("certs/localhost.pfx", "123456"); // Pfad und Passwort zum Zertifikat
    //});
});



builder.Services.AddControllers().AddJsonOptions(options =>
{
    options.JsonSerializerOptions.IncludeFields = true;
});


var app = builder.Build();

//Generate/migrate db, SQLite does not create missing directories
Directory.CreateDirectory("data");
using (var scope = app.Services.CreateScope())
{
    var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
    // Migrate() takes a lock that is stored in the database. If the power is cut while it is held,
    // every later start would wait for it forever, so only take it when there is something to do.
    if (db.Database.GetPendingMigrations().Any())
    {
        db.Database.Migrate();
    }
}

// Configure the HTTP request pipeline.
if (!app.Environment.IsDevelopment())
{
    app.UseExceptionHandler("/Error");
}

app.UseRouting();

// lets browsers revalidate the files, so an update never runs with an outdated blazor.server.js
app.MapStaticAssets();
app.MapGet("/backups/download", (string file) =>
{
    var path = EventBackup.Find(file);
    return path == null
        ? Results.NotFound()
        : Results.File(File.ReadAllBytes(path), "application/json", Path.GetFileName(path));
});
app.MapBlazorHub();
app.MapFallbackToPage("/_Host");
app.Run();
