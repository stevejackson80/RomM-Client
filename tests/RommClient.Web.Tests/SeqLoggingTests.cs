using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Options;
using OpenTelemetry.Exporter;

namespace RommClient.Web.Tests;

/// <summary>Tests for sending the apps' logs and traces to Seq (set up in the shared service defaults the website and the API use).</summary>
public sealed class SeqLoggingTests
{
    private static OtlpExporterOptions SeqExporter(string name, Dictionary<string, string?> settings)
    {
        HostApplicationBuilder builder = Host.CreateApplicationBuilder(new HostApplicationBuilderSettings { EnvironmentName = "Production" });
        builder.Configuration.AddInMemoryCollection(settings);
        builder.AddServiceDefaults();
        using (ServiceProvider services = builder.Services.BuildServiceProvider())
        {
            return services.GetRequiredService<IOptionsMonitor<OtlpExporterOptions>>().Get(name);
        }
    }

    [Fact]
    public void With_an_address_and_a_key_logs_and_traces_go_to_Seq_with_that_key()
    {
        Dictionary<string, string?> settings = new() { ["Seq:ServerUrl"] = "http://seq.example:5341/", ["Seq:ApiKey"] = "test-key" };

        OtlpExporterOptions logs = SeqExporter("seq-logs", settings);
        OtlpExporterOptions traces = SeqExporter("seq-traces", settings);

        Assert.Equal(new Uri("http://seq.example:5341/ingest/otlp/v1/logs"), logs.Endpoint);
        Assert.Equal(new Uri("http://seq.example:5341/ingest/otlp/v1/traces"), traces.Endpoint);
        Assert.Equal(OtlpExportProtocol.HttpProtobuf, logs.Protocol);
        Assert.Equal("X-Seq-ApiKey=test-key", logs.Headers);
        Assert.Equal("X-Seq-ApiKey=test-key", traces.Headers);
    }

    [Fact]
    public void Without_a_key_nothing_is_set_up_for_Seq()
    {
        OtlpExporterOptions logs = SeqExporter("seq-logs", new() { ["Seq:ServerUrl"] = "http://seq.example:5341", ["Seq:ApiKey"] = "" });

        Assert.Null(logs.Headers);
        Assert.Equal(new OtlpExporterOptions().Endpoint, logs.Endpoint);   // OpenTelemetry's own default, untouched
    }

    [Theory]
    [InlineData("seq.example:5341")]            // no scheme
    [InlineData("http://seq.example:5341?x=1")] // a query, which would end up in front of the ingest path
    public void An_address_that_is_not_a_plain_web_address_leaves_Seq_out_without_stopping_the_app(string address)
    {
        OtlpExporterOptions logs = SeqExporter("seq-logs", new() { ["Seq:ServerUrl"] = address, ["Seq:ApiKey"] = "test-key" });

        Assert.Null(logs.Headers);
        Assert.Equal(new OtlpExporterOptions().Endpoint, logs.Endpoint);
    }
}
