using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Diagnostics.HealthChecks;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Diagnostics.HealthChecks;
using Microsoft.Extensions.Http.Resilience;
using Microsoft.Extensions.Logging;
using OpenTelemetry;
using OpenTelemetry.Exporter;
using OpenTelemetry.Logs;
using OpenTelemetry.Metrics;
using OpenTelemetry.Resources;
using OpenTelemetry.Trace;

namespace Microsoft.Extensions.Hosting;

// Adds common Aspire services: service discovery, resilience, health checks, and OpenTelemetry.
// This project should be referenced by each service project in your solution.
// To learn more about using this project, see https://aka.ms/aspire/service-defaults
/// <summary>The settings every service of the website shares: health checks, telemetry, service discovery and resilient HTTP clients.</summary>
public static class Extensions
{
    private const string HealthEndpointPath = "/health";
    private const string AlivenessEndpointPath = "/alive";

    public static TBuilder AddServiceDefaults<TBuilder>(this TBuilder builder) where TBuilder : IHostApplicationBuilder
    {
        builder.ConfigureOpenTelemetry();

        builder.AddDefaultHealthChecks();

        builder.Services.AddServiceDiscovery();

        builder.Services.ConfigureHttpClientDefaults(http =>
        {
            // Turn on resilience by default, retrying only requests that are safe to repeat. A POST is never sent twice: a second
            // report after one whose answer was lost would be stored twice and open a second GitHub issue (the website's reports
            // client, and the API's own GitHub client).
            // Each try may run 25 seconds, longer than any client's own HttpClient.Timeout (15 s for reports, 20 s for GitHub), so the
            // client's timeout is the one that ends a slow request. The circuit breaker must sample over at least twice a try.
            http.AddStandardResilienceHandler(o =>
            {
                o.Retry.DisableForUnsafeHttpMethods();
                o.AttemptTimeout.Timeout = TimeSpan.FromSeconds(25);
                o.CircuitBreaker.SamplingDuration = TimeSpan.FromSeconds(50);
            });

            // Turn on service discovery by default
            http.AddServiceDiscovery();
        });

        // Uncomment the following to restrict the allowed schemes for service discovery.
        // builder.Services.Configure<ServiceDiscoveryOptions>(options =>
        // {
        //     options.AllowedSchemes = ["https"];
        // });

        return builder;
    }

    public static TBuilder ConfigureOpenTelemetry<TBuilder>(this TBuilder builder) where TBuilder : IHostApplicationBuilder
    {
        builder.Logging.AddOpenTelemetry(logging =>
        {
            logging.IncludeFormattedMessage = true;
            logging.IncludeScopes = true;
        });

        // Every log, span and metric carries the application's name, e.g. "RomM Client API (prod)", as an "Application" attribute.
        // It is also the service name, except under the AppHost: the Aspire dashboard matches telemetry to its resources by the
        // service name it sets (OTEL_SERVICE_NAME), and telemetry under any other name shows up apart from the resource.
        string applicationName = ApplicationName(builder);
        bool serviceNameFromAspire = !string.IsNullOrWhiteSpace(builder.Configuration["OTEL_SERVICE_NAME"]);
        builder.Services.AddOpenTelemetry()
            .ConfigureResource(resource =>
            {
                if (!serviceNameFromAspire) resource.AddService(applicationName);
                resource.AddAttributes([new KeyValuePair<string, object>("Application", applicationName)]);
            })
            .WithMetrics(metrics =>
            {
                metrics.AddAspNetCoreInstrumentation()
                    .AddHttpClientInstrumentation()
                    .AddRuntimeInstrumentation();
            })
            .WithTracing(tracing =>
            {
                tracing.AddSource(builder.Environment.ApplicationName)
                    .AddAspNetCoreInstrumentation(tracing =>
                        // Exclude health check requests from tracing
                        tracing.Filter = context =>
                            !context.Request.Path.StartsWithSegments(HealthEndpointPath)
                            && !context.Request.Path.StartsWithSegments(AlivenessEndpointPath)
                    )
                    // Uncomment the following line to enable gRPC instrumentation (requires the OpenTelemetry.Instrumentation.GrpcNetClient package)
                    //.AddGrpcClientInstrumentation()
                    .AddHttpClientInstrumentation();
            });

        builder.AddOpenTelemetryExporters();

        return builder;
    }

    private static TBuilder AddOpenTelemetryExporters<TBuilder>(this TBuilder builder) where TBuilder : IHostApplicationBuilder
    {
        // Two destinations, so each signal gets its own exporters: UseOtlpExporter() sends to one place only, and cannot be
        // combined with the per-signal AddOtlpExporter().

        // The Aspire dashboard, when the AppHost runs the app: everything, set up from the OTEL_EXPORTER_OTLP_* variables it passes in.
        if (!string.IsNullOrWhiteSpace(builder.Configuration["OTEL_EXPORTER_OTLP_ENDPOINT"]))
        {
            builder.Services.AddOpenTelemetry()
                .WithLogging(logging => logging.AddOtlpExporter())
                .WithMetrics(metrics => metrics.AddOtlpExporter())
                .WithTracing(tracing => tracing.AddOtlpExporter());
        }

        // Seq, when "Seq:ServerUrl" and "Seq:ApiKey" are both set: logs and traces (Seq does not store metrics), over OTLP/HTTP.
        // The API key comes from the environment (Seq__ApiKey), never from the repository.
        string? seqUrl = builder.Configuration["Seq:ServerUrl"];
        string? seqApiKey = builder.Configuration["Seq:ApiKey"];
        if (!string.IsNullOrWhiteSpace(seqUrl) && !string.IsNullOrWhiteSpace(seqApiKey))
        {
            // A wrong address must not stop the app: it runs without Seq and says so (there is no logger yet).
            if (!Uri.TryCreate(seqUrl.TrimEnd('/') + "/ingest/otlp/", UriKind.Absolute, out Uri? ingest) || ingest.Scheme is not ("http" or "https")
                || ingest.Query.Length > 0 || ingest.Fragment.Length > 0)
            {
                // The value is not printed: a mistyped address may hold a password or a key.
                Console.Error.WriteLine("Seq:ServerUrl is not an http or https address, so nothing is sent to Seq.");
                return builder;
            }
            builder.Services.AddOpenTelemetry()
                .WithLogging(logging => logging.AddOtlpExporter("seq-logs", options => ConfigureSeqExporter(options, new Uri(ingest, "v1/logs"), seqApiKey)))
                .WithTracing(tracing => tracing.AddOtlpExporter("seq-traces", options => ConfigureSeqExporter(options, new Uri(ingest, "v1/traces"), seqApiKey)));
        }

        // Uncomment the following lines to enable the Azure Monitor exporter (requires the Azure.Monitor.OpenTelemetry.AspNetCore package)
        //if (!string.IsNullOrEmpty(builder.Configuration["APPLICATIONINSIGHTS_CONNECTION_STRING"]))
        //{
        //    builder.Services.AddOpenTelemetry()
        //       .UseAzureMonitor();
        //}

        return builder;
    }

    /// <summary>Points an OTLP exporter at one of Seq's ingest endpoints, with the app's Seq API key.</summary>
    private static void ConfigureSeqExporter(OtlpExporterOptions options, Uri endpoint, string apiKey)
    {
        // Set in code, the endpoint is used as it is: the signal's path is not added to it.
        options.Endpoint = endpoint;
        options.Protocol = OtlpExportProtocol.HttpProtobuf;
        options.Headers = $"X-Seq-ApiKey={apiKey}";
        // A plain client of its own. Left to IHttpClientFactory, the exporter's client would get the standard resilience handler that
        // ConfigureHttpClientDefaults gives every client, retrying on top of the exporter's own retries and timeout.
        options.HttpClientFactory = () => new HttpClient { Timeout = TimeSpan.FromMilliseconds(options.TimeoutMilliseconds) };
    }

    /// <summary>
    /// "Seq:ApplicationName" (or the assembly's name) with " (dev)" in the Development environment, " (prod)" in Production and the
    /// environment's own name in any other, so a local run's logs cannot be mistaken for the live site's.
    /// </summary>
    private static string ApplicationName(IHostApplicationBuilder builder)
    {
        string? configured = builder.Configuration["Seq:ApplicationName"];
        string name = string.IsNullOrWhiteSpace(configured) ? builder.Environment.ApplicationName : configured.Trim();
        string environment = builder.Environment.IsDevelopment() ? "dev" : builder.Environment.IsProduction() ? "prod" : builder.Environment.EnvironmentName.ToLowerInvariant();
        return $"{name} ({environment})";
    }

    public static TBuilder AddDefaultHealthChecks<TBuilder>(this TBuilder builder) where TBuilder : IHostApplicationBuilder
    {
        builder.Services.AddHealthChecks()
            // Add a default liveness check to ensure app is responsive
            .AddCheck("self", () => HealthCheckResult.Healthy(), ["live"]);

        return builder;
    }

    public static WebApplication MapDefaultEndpoints(this WebApplication app)
    {
        // Always on (not only in development): Docker's health check uses them. They answer only "healthy" or "unhealthy",
        // with no detail, and the database check says nothing about the data.
        {
            // All health checks must pass for app to be considered ready to accept traffic after starting
            app.MapHealthChecks(HealthEndpointPath);

            // Only health checks tagged with the "live" tag must pass for app to be considered alive
            app.MapHealthChecks(AlivenessEndpointPath, new HealthCheckOptions
            {
                Predicate = r => r.Tags.Contains("live")
            });
        }

        return app;
    }
}
