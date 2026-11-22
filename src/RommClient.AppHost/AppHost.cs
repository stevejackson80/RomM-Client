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
    .WithEnvironment("GitHub__Repository", builder.Configuration["GitHub:Repository"] ?? "stevejackson80/RomM-Client");

if (builder.Configuration["GitHub:Token"] is { Length: > 0 } token)
    api.WithEnvironment("GitHub__Token", token);

builder.AddDockerfile("web", "../..", "src/RommClient.Web/Dockerfile")
    .WithHttpEndpoint(port: 5090, targetPort: 8080, name: "http")
    .WithHttpHealthCheck("/health")
    .WithExternalHttpEndpoints()
    .WithEnvironment("ASPNETCORE_ENVIRONMENT", "Development")
    .WithEnvironment("Api__BaseUrl", api.GetEndpoint("http"))   // container to container: Aspire fills in the API container's address
    .WaitFor(api);

builder.Build().Run();
