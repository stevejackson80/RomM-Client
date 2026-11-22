using Microsoft.AspNetCore.HttpOverrides;
using RommClient.Web.Components;
using RommClient.Web.Services;

WebApplicationBuilder builder = WebApplication.CreateBuilder(args);
builder.AddServiceDefaults();

builder.Services.AddRazorComponents();
builder.Services.AddMemoryCache();
builder.Services.AddSingleton(TimeProvider.System);
builder.Services.AddSingleton<SubmitThrottle>();

builder.Services.AddHttpClient<ReleaseFeed>(http => http.Timeout = TimeSpan.FromSeconds(5));
builder.Services.AddHttpClient<IReportsClient, ReportsClient>(http =>
{
    // Where the API is: set by the AppHost locally and by the compose file in production.
    http.BaseAddress = new Uri(builder.Configuration["Api:BaseUrl"] ?? "http://localhost:5080");
    http.Timeout = TimeSpan.FromSeconds(15);
});

bool trustForwarded = builder.Configuration.GetValue<bool>("Web:TrustForwardedHeaders");

// Behind a reverse proxy the visitor's address is in X-Forwarded-For (used to limit the feedback form). Only trusted when asked.
if (trustForwarded)
{
    builder.Services.Configure<ForwardedHeadersOptions>(o =>
    {
        o.ForwardedHeaders = ForwardedHeaders.XForwardedFor | ForwardedHeaders.XForwardedProto;
        o.KnownIPNetworks.Clear();
        o.KnownProxies.Clear();
    });
}

WebApplication app = builder.Build();

if (trustForwarded) app.UseForwardedHeaders();

if (!app.Environment.IsDevelopment())
{
    app.UseExceptionHandler("/Error", createScopeForErrors: true);
}
app.UseStatusCodePagesWithReExecute("/not-found", createScopeForStatusCodePages: true);
app.UseAntiforgery();

app.MapDefaultEndpoints();
app.MapStaticAssets();
app.MapRazorComponents<App>();

app.Run();

/// <summary>Lets the tests start the website.</summary>
public partial class Program;
