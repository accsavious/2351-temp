using Microsoft.EntityFrameworkCore;
using Day32Demo.Components;
using Day32Demo.Data;
using Day32Demo.Services;
using Day32Demo.Utilities;

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddRazorComponents()
    .AddInteractiveServerComponents();

builder.Services.AddDbContext<StoreDbContext>(options =>
    options.UseSqlite("Data Source=Day32Store.db"));

// IDbContextFactory: one short-lived context per operation (ProductService, ConcurrencySimulator)
builder.Services.AddDbContextFactory<StoreDbContext>(options =>
    options.UseSqlite("Data Source=Day32Store.db"), ServiceLifetime.Scoped);

builder.Services.AddScoped<ProductService>();
builder.Services.AddScoped<ConcurrencySimulator>();

var app = builder.Build();

// Recreate database to ensure RowVersion column exists
using (var scope = app.Services.CreateScope())
{
    var db = scope.ServiceProvider.GetRequiredService<StoreDbContext>();
    // Demo and practice only: deletes the whole database on every start. Never use this in an app with data you need to keep.
    // In a real app, do not delete data: mark records removed instead, as Day 30 does with its IsRemoved flag.
    db.Database.EnsureDeleted();
    db.Database.EnsureCreated();
}

if (!app.Environment.IsDevelopment())
{
    app.UseExceptionHandler("/Error");
    app.UseHsts();
}

app.UseHttpsRedirection();
app.UseStaticFiles();
app.UseAntiforgery();

app.MapRazorComponents<App>()
    .AddInteractiveServerRenderMode();

app.Run();
