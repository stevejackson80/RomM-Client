using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using RommClient.Web.Services;

namespace RommClient.Web.Tests;

/// <summary>Starts the website for a test with a fixed release list instead of asking GitHub.</summary>
internal sealed class WebFactory(string releaseList) : WebApplicationFactory<Program>
{
    public FakeReports Reports { get; } = new();

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment("Development");
        builder.ConfigureServices(services =>
        {
            services.RemoveAll<IReportsClient>();
            services.AddSingleton<IReportsClient>(Reports);
            services.AddHttpClient<ReleaseFeed>().ConfigurePrimaryHttpMessageHandler(() => new FixedHandler(releaseList));
        });
    }
}
