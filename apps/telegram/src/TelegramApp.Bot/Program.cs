using Microsoft.EntityFrameworkCore;
using TelegramApp.Bot;

HostApplicationBuilder builder = Host.CreateApplicationBuilder(args);
builder.Services.AddTelegramApp(builder.Configuration);
using IHost app = builder.Build();

// one instance on one server: it brings its database up to date before taking messages
await using (TelegramDbContext db = await app.Services.GetRequiredService<IDbContextFactory<TelegramDbContext>>().CreateDbContextAsync())
{
    await db.Database.MigrateAsync();
}

await app.RunAsync();
