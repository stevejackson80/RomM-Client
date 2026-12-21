// Runs the website and the API for local development, in Docker containers:
//
//     dotnet run --project src/RommClient.AppHost
//
// Aspire builds the API and the website from their Dockerfiles (the same ones deploy/docker-compose.yml uses), starts them on one
// Docker network and opens its dashboard (resources, logs, traces, metrics).
//
// The database is the PostgreSQL server you point it at, not a container. Give the AppHost its connection string as a user secret
// (kept outside the repository, never committed):
//
//     dotnet user-secrets set "ConnectionStrings:reports" "Host=<server>;Port=5432;Database=<database>;Username=<user>;Password=<password>;Gss Encryption Mode=Disable" --project src/RommClient.AppHost
//
// To have issue reports also opened on GitHub while developing, give it a token (it is passed to the API container only):
//
//     dotnet user-secrets set "GitHub:Token" "<a token with Issues: read and write on the repository>" --project src/RommClient.AppHost
//
// Without a token the reports are stored and the issues wait.
//
// To also send the API's and the website's logs and traces to Seq, give it the server and a Seq API key for each (an app without
// a key sends nothing there):
//
//     dotnet user-secrets set "Seq:ServerUrl" "http://<seq server>:5341" --project src/RommClient.AppHost
//     dotnet user-secrets set "Parameters:seq-api-key-api" "<key>" --project src/RommClient.AppHost
//     dotnet user-secrets set "Parameters:seq-api-key-web" "<key>" --project src/RommClient.AppHost
//
// The apps run in containers, so "localhost" is the container itself: give Seq's machine name or address, or
// host.docker.internal for a Seq server on this machine.

IDistributedApplicationBuilder builder = DistributedApplication.CreateBuilder(args);

if (string.IsNullOrWhiteSpace(builder.Configuration["ConnectionStrings:reports"]))
    throw new InvalidOperationException(
        "The reports database is not set. Run: dotnet user-secrets set \"ConnectionStrings:reports\" \"Host=...;Database=...;Username=...;Password=...\" --project src/RommClient.AppHost");

IResourceBuilder<IResourceWithConnectionString> reportsDb = builder.AddConnectionString("reports");   // ConnectionStrings:reports, from the user secrets

IResourceBuilder<ContainerResource> api = builder.AddDockerfile("api", "../..", "src/RommClient.Api/Dockerfile")
    .WithHttpEndpoint(port: 5080, targetPort: 8080, name: "http")
    .WithHttpHealthCheck("/health")
    .WithReference(reportsDb)          // the connection string, as ConnectionStrings__reports
    .WithEnvironment("ASPNETCORE_ENVIRONMENT", "Development")
    .WithEnvironment("GitHub__Repository", builder.Configuration["GitHub:Repository"] ?? "stevejackson80/RomM-Client")
    .WithOtlpExporter();   // logs, traces and metrics to the dashboard (a container is only given its address when asked)

if (builder.Configuration["GitHub:Token"] is { Length: > 0 } token)
    api.WithEnvironment("GitHub__Token", token);

IResourceBuilder<ContainerResource> web = builder.AddDockerfile("web", "../..", "src/RommClient.Web/Dockerfile")
    .WithHttpEndpoint(port: 5090, targetPort: 8080, name: "http")
    .WithHttpHealthCheck("/health")
    .WithExternalHttpEndpoints()
    .WithEnvironment("ASPNETCORE_ENVIRONMENT", "Development")
    .WithEnvironment("Api__BaseUrl", api.GetEndpoint("http"))   // container to container: Aspire fills in the API container's address
    .WithOtlpExporter()
    .WaitForStart(api);   // not until healthy: the website only needs the API for the feedback form, and copes without it

WithSeq(api, "seq-api-key-api");
WithSeq(web, "seq-api-key-web");

builder.Build().Run();

// Passes Seq's address and the app's own key to its container, when both are set. The key is a secret parameter, so the dashboard
// masks it.
void WithSeq(IResourceBuilder<ContainerResource> resource, string keyParameter)
{
    if (builder.Configuration["Seq:ServerUrl"] is not { Length: > 0 } seqUrl || string.IsNullOrWhiteSpace(builder.Configuration[$"Parameters:{keyParameter}"])) return;
    resource.WithEnvironment("Seq__ServerUrl", seqUrl).WithEnvironment("Seq__ApiKey", builder.AddParameter(keyParameter, secret: true));
}
