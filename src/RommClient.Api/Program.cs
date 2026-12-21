using System.Threading.RateLimiting;
using Microsoft.AspNetCore.HttpOverrides;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using RommClient.Api.Background;
using RommClient.Api.Data;
using RommClient.Api.GitHub;
using RommClient.Api.Reports;
using RommClient.Contracts;

WebApplicationBuilder builder = WebApplication.CreateBuilder(args);
builder.AddServiceDefaults();

builder.Services.Configure<ReportOptions>(builder.Configuration.GetSection(ReportOptions.Section));
builder.Services.Configure<GitHubOptions>(builder.Configuration.GetSection(GitHubOptions.Section));
builder.Services.AddSingleton(TimeProvider.System);
builder.Services.AddSingleton<ReportMapper>();

// The same JSON the app writes (see ReportJson); anything else falls back to the usual rules.
builder.Services.ConfigureHttpJsonOptions(o => o.SerializerOptions.TypeInfoResolverChain.Insert(0, ReportJson.Default));

builder.WebHost.ConfigureKestrel(k => k.Limits.MaxRequestBodySize = ReportLimits.RequestBytes);

string? connection = builder.Configuration.GetConnectionString("reports");
builder.Services.AddDbContext<ReportsDb>(o => o.UseReportsDatabase(connection));
builder.Services.AddHealthChecks().AddDbContextCheck<ReportsDb>("database", customTestQuery: ReportsDatabase.AnswersAsync);

// GitHub: the token stays on the server. With none set, issue reports are stored and wait.
builder.Services.AddHttpClient<GitHubIssueClient>((sp, http) =>
{
    http.BaseAddress = new Uri("https://api.github.com/");
    http.DefaultRequestHeaders.UserAgent.ParseAdd("RommClient-Api");
    http.DefaultRequestHeaders.Accept.ParseAdd("application/vnd.github+json");
    http.DefaultRequestHeaders.Add("X-GitHub-Api-Version", "2022-11-28");
    http.Timeout = TimeSpan.FromSeconds(20);
});
builder.Services.AddTransient<IGitHubIssues>(sp => sp.GetRequiredService<GitHubIssueClient>());
builder.Services.AddHostedService<IssueForwardingService>();
builder.Services.AddHostedService<RetentionService>();

// One sender may only send so many reports in a window; the sender is told when to try again.
builder.Services.AddRateLimiter(limiter =>
{
    limiter.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
    limiter.AddPolicy(ReportEndpoints.RateLimitPolicy, context =>
    {
        ReportOptions o = context.RequestServices.GetRequiredService<IOptions<ReportOptions>>().Value;
        return RateLimitPartition.GetFixedWindowLimiter(context.Connection.RemoteIpAddress?.ToString() ?? "unknown", _ => new FixedWindowRateLimiterOptions
        {
            PermitLimit = Math.Max(1, o.RateLimitPerWindow),
            Window = TimeSpan.FromMinutes(Math.Max(1, o.RateLimitWindowMinutes)),
            QueueLimit = 0,
        });
    });
    limiter.OnRejected = (context, _) =>
    {
        if (context.Lease.TryGetMetadata(MetadataName.RetryAfter, out TimeSpan wait))
            context.HttpContext.Response.Headers.RetryAfter = ((int)Math.Ceiling(wait.TotalSeconds)).ToString();
        return ValueTask.CompletedTask;
    };
});

if (builder.Configuration.GetValue<bool>($"{ReportOptions.Section}:{nameof(ReportOptions.TrustForwardedHeaders)}"))
{
    builder.Services.Configure<ForwardedHeadersOptions>(o =>
    {
        o.ForwardedHeaders = ForwardedHeaders.XForwardedFor | ForwardedHeaders.XForwardedProto;
        o.KnownIPNetworks.Clear();   // the API is only reachable through the proxy (see the compose file)
        o.KnownProxies.Clear();
    });
}

WebApplication app = builder.Build();

if (builder.Configuration.GetValue<bool>($"{ReportOptions.Section}:{nameof(ReportOptions.TrustForwardedHeaders)}"))
    app.UseForwardedHeaders();

// Make sure the database is there and up to date before anything is accepted, waiting for it if PostgreSQL is still starting.
using (IServiceScope scope = app.Services.CreateScope())
{
    ReportsDb db = scope.ServiceProvider.GetRequiredService<ReportsDb>();
    if (db.Database.IsNpgsql())
    {
        ILogger startup = app.Services.GetRequiredService<ILoggerFactory>().CreateLogger(typeof(DatabaseStartup));
        try
        {
            // No token: the host has not started, so ApplicationStopping would never fire, and a stop (SIGTERM) ends the process.
            await DatabaseStartup.MigrateWhenReadyAsync(ct => db.Database.MigrateAsync(ct), Task.Delay, TimeProvider.System, startup, CancellationToken.None);
        }
        catch (Exception ex)
        {
            // Said here, and the services disposed, so the reason the API stopped reaches Seq before the process ends.
            startup.LogCritical(ex, "The database could not be brought up to date, so the API is stopping.");
            scope.Dispose();   // before the services it came from (disposing it again on the way out does nothing)
            await app.DisposeAsync();
            throw;
        }
    }
    else await db.Database.EnsureCreatedAsync();   // tests use an in-memory database with no migrations
}

// A report is small: anything declared larger than the limit is refused before it is read (Kestrel enforces the same limit
// for bodies that do not declare their size).
app.Use(async (context, next) =>
{
    if (context.Request.ContentLength > ReportLimits.RequestBytes)
    {
        context.Response.StatusCode = StatusCodes.Status413PayloadTooLarge;
        return;
    }
    await next();
});

app.UseRateLimiter();
app.MapDefaultEndpoints();
app.MapReportEndpoints();

app.Run();

/// <summary>Lets the tests start the API.</summary>
public partial class Program;
