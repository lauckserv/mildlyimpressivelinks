using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Diagnostics.HealthChecks;
using Microsoft.AspNetCore.HttpOverrides;
using Microsoft.EntityFrameworkCore;
using MildlyImpressive.Web.Auth;
using MildlyImpressive.Web.Components;
using MildlyImpressive.Web.Data;
using MildlyImpressive.Web.Endpoints;
using MildlyImpressive.Web.Metrics;
using MildlyImpressive.Web.Options;
using MildlyImpressive.Web.Services;

var builder = WebApplication.CreateBuilder(args);
var migrateOnly = args.Contains("--migrate");

var connectionString = builder.Configuration.GetConnectionString("Default")
    ?? throw new InvalidOperationException("ConnectionStrings:Default is not configured.");

builder.Services.Configure<AppOptions>(builder.Configuration.GetSection(AppOptions.Section));
builder.Services.Configure<AuthOptions>(builder.Configuration.GetSection(AuthOptions.Section));
builder.Services.Configure<MetricsOptions>(builder.Configuration.GetSection(MetricsOptions.Section));
builder.Services.Configure<MediaOptions>(builder.Configuration.GetSection(MediaOptions.Section));
builder.Services.Configure<SmtpOptions>(builder.Configuration.GetSection(SmtpOptions.Section));

// Registers both IDbContextFactory (singleton, for Blazor/background work) and a scoped AppDbContext (for Identity).
builder.Services.AddDbContextFactory<AppDbContext>(o => o.UseNpgsql(connectionString));

if (migrateOnly)
{
    var migrator = builder.Build();
    await Migrator.MigrateAsync(migrator.Services, migrator.Logger, CancellationToken.None);
    return;
}

builder.Services.AddDataProtection()
    .SetApplicationName("mildly-impressive")
    .PersistKeysToDbContext<AppDbContext>();

builder.AddAppAuthentication();

builder.Services.Configure<ForwardedHeadersOptions>(o =>
{
    // X-Forwarded-Host is deliberately not honoured: links in emails come from App:BaseUrl or the request's real Host,
    // never from a header the client can set.
    o.ForwardedHeaders = ForwardedHeaders.XForwardedFor | ForwardedHeaders.XForwardedProto;
    var appConfig = builder.Configuration.GetSection(AppOptions.Section).Get<AppOptions>() ?? new AppOptions();
    if (!string.IsNullOrWhiteSpace(appConfig.KnownNetworks))
    {
        o.KnownIPNetworks.Clear();
        o.KnownProxies.Clear();
        foreach (var cidr in appConfig.KnownNetworks.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            o.KnownIPNetworks.Add(System.Net.IPNetwork.Parse(cidr));
        }
    }
    else if (appConfig.TrustAllProxies)
    {
        o.KnownIPNetworks.Clear();
        o.KnownProxies.Clear();
    }
});

// The middleware below sends X-Frame-Options: DENY on every response; don't add a second, weaker value.
builder.Services.AddAntiforgery(o => o.SuppressXFrameOptionsHeader = true);
builder.Services.AddMemoryCache();
builder.Services.AddSingleton<PageService>();
builder.Services.AddSingleton<PageAccess>();
builder.Services.AddSingleton<MediaStore>();
builder.Services.AddSingleton<SiteSettings>();
builder.Services.AddSingleton<IAppEmailSender, SmtpEmailSender>();
builder.Services.AddSingleton<InviteService>();
builder.Services.AddScoped<BootstrapAdmin>();
builder.Services.AddSingleton<MildlyImpressive.Web.Social.SocialIcons>();

builder.Services.AddSingleton<MetricsQueue>();
builder.Services.AddSingleton<VisitorHasher>();
builder.Services.AddSingleton<MetricsRecorder>();
builder.Services.AddSingleton<MetricsQueryService>();
builder.Services.AddSingleton<MetricsRollupService>();
builder.Services.AddHostedService<MetricsWriter>();
builder.Services.AddHostedService(sp => sp.GetRequiredService<MetricsRollupService>());

builder.Services.AddRazorPages();
builder.Services.AddRouting(o => o.LowercaseUrls = true);
builder.Services.AddRazorComponents().AddInteractiveServerComponents(o =>
{
    o.DetailedErrors = builder.Environment.IsDevelopment();
});
builder.Services.AddCascadingAuthenticationState();
builder.Services.AddHttpContextAccessor();

builder.Services.AddHealthChecks()
    .AddNpgSql(connectionString, name: "postgres", tags: ["ready"]);

var app = builder.Build();

if (app.Configuration.GetValue("Database:MigrateOnStartup", false))
{
    await Migrator.MigrateAsync(app.Services, app.Logger, CancellationToken.None);
}

try
{
    await AdminSeeder.SeedAsync(app.Services, app.Logger);
}
catch (Exception ex)
{
    app.Logger.LogError(ex, "Bootstrap admin seeding failed (is the database migrated?)");
}

app.UseForwardedHeaders();

// No page may be framed by another site (clickjacking on the admin and sign-in pages).
app.Use((ctx, next) =>
{
    var headers = ctx.Response.Headers;
    headers.XFrameOptions = "DENY";
    headers.ContentSecurityPolicy = "frame-ancestors 'none'";
    headers.XContentTypeOptions = "nosniff";
    return next(ctx);
});

if (!app.Environment.IsDevelopment())
{
    app.UseExceptionHandler("/error", createScopeForErrors: true);
}

app.MapHealthChecks("/healthz/live", new HealthCheckOptions { Predicate = _ => false });
app.MapHealthChecks("/healthz/ready", new HealthCheckOptions { Predicate = c => c.Tags.Contains("ready") });

app.UseStatusCodePagesWithReExecute("/error", "?code={0}", createScopeForStatusCodePages: true);

app.UseAuthentication();
app.UseAuthorization();
app.UseAntiforgery();

app.MapStaticAssets();
app.MapPublicEndpoints();
app.MapRazorPages();
app.MapRazorComponents<App>()
    // Blazor would add its own "frame-ancestors 'self'"; the middleware above already sends 'none'.
    .AddInteractiveServerRenderMode(o => o.ContentSecurityFrameAncestorsPolicy = null);

app.Run();

public partial class Program;
