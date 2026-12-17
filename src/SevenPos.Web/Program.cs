using Microsoft.EntityFrameworkCore;
using SevenPos.Core.Cash;
using SevenPos.Core.Catalog;
using SevenPos.Core.Data;
using SevenPos.Core.Guests;
using SevenPos.Core.Invoicing;
using SevenPos.Core.Organization;
using SevenPos.Core.Promotions;
using SevenPos.Core.Reports;
using SevenPos.Core.Settings;
using SevenPos.Core.Tickets;
using SevenPos.Web.Components;

var builder = WebApplication.CreateBuilder(args);

// Add services to the container.
builder.Services.AddRazorComponents()
    .AddInteractiveServerComponents();

// Central PostgreSQL database. Locally the connection string comes from user secrets
// (outside the repo, see docs/getting-started.md); in other environments from the
// ConnectionStrings__Pos environment variable. It is never stored in the repository.
var connectionString = builder.Configuration.GetConnectionString("Pos")
    ?? throw new InvalidOperationException(
        "Missing connection string 'Pos'. For local development run: " +
        "dotnet user-secrets set \"ConnectionStrings:Pos\" \"Host=localhost;Port=5432;Database=sevenpos;Username=sevenpos;Password=<your password>\" --project src/SevenPos.Web");
builder.Services.AddDbContextFactory<PosDbContext>(o => PosDatabase.Configure(o, connectionString));

builder.Services.AddSingleton(TimeProvider.System);
builder.Services.AddScoped<LoginService>();
builder.Services.AddScoped<GuestService>();
builder.Services.AddScoped<PriceListService>();
builder.Services.AddScoped<CurrencyService>();
builder.Services.AddScoped<TicketSettingsService>();
builder.Services.AddScoped<CatalogAdminService>();
builder.Services.AddScoped<ModifierAdminService>();
builder.Services.AddScoped<TicketService>();
builder.Services.AddScoped<PromotionService>();
builder.Services.AddScoped<PromotionAdminService>();
builder.Services.AddScoped<GarmentInventoryService>();
builder.Services.AddScoped<GarmentControlService>();
builder.Services.AddScoped<DeliveryService>();
builder.Services.AddScoped<ShiftService>();
builder.Services.AddScoped<ShiftReportService>();
builder.Services.AddScoped<DashboardService>();
builder.Services.AddScoped<PaymentService>();
builder.Services.AddScoped<ReceivablesService>();
builder.Services.AddScoped<InvoiceService>();
builder.Services.AddScoped<BranchService>();
builder.Services.AddScoped<UserService>();
// Who is logged in. Scoped = one per browser connection (Blazor Server circuit).
builder.Services.AddScoped<PosSession>();
builder.Services.AddScoped<SevenPos.UI.Login.TerminalBranchStore>();

var app = builder.Build();

// Create/update tables and load sample data on startup.
using (var scope = app.Services.CreateScope())
{
    var dbFactory = scope.ServiceProvider.GetRequiredService<IDbContextFactory<PosDbContext>>();
    using (var db = dbFactory.CreateDbContext()) db.Database.Migrate();
    // Sample branch, users (Admin 1234, Mercadotecnia 5678) and the 2026 catalog: never in production.
    if (app.Environment.IsDevelopment()) await SeedData.LoadAsync(dbFactory, TimeProvider.System);
}

// Configure the HTTP request pipeline.
if (!app.Environment.IsDevelopment())
{
    app.UseExceptionHandler("/Error", createScopeForErrors: true);
    // The default HSTS value is 30 days. You may want to change this for production scenarios, see https://aka.ms/aspnetcore-hsts.
    app.UseHsts();
}

app.UseHttpsRedirection();

app.UseStaticFiles(new StaticFileOptions
{
    // In Development the browser must ask for a newer file every time (it gets a quick "not modified" when
    // nothing changed). .NET 8 keeps the same name for the component styles bundle across builds, so a cached
    // copy would show new markup with old styles after switching branches.
    OnPrepareResponse = context =>
    {
        if (app.Environment.IsDevelopment()) context.Context.Response.Headers.CacheControl = "no-cache";
    },
});
app.UseAntiforgery();

app.MapRazorComponents<App>()
    .AddInteractiveServerRenderMode()
    .AddAdditionalAssemblies(typeof(SevenPos.UI.UiAssembly).Assembly);

app.Run();
