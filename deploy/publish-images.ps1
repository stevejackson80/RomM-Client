# Builds the reports API and the website as container images and pushes them to the local Docker registry,
# using each project's LocalRegistry publish profile (src/RommClient.*/Properties/PublishProfiles/LocalRegistry.pubxml).
# The registry's address is read from each project's profile (ContainerRegistry), so the scripts don't change when it moves.
#
#   ./deploy/publish-images.ps1
#
# The registry is plain HTTP, so the SDK is told it may use it (for this run only).

$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot

foreach ($project in 'RommClient.Api', 'RommClient.Web') {
    $registry = dotnet msbuild (Join-Path $root "src/$project") -p:PublishProfile=LocalRegistry -getProperty:ContainerRegistry
    # MSBuild writes its errors to stdout, so on a failure they are in $registry: show them.
    if ($LASTEXITCODE -ne 0 -or -not $registry) { throw "Couldn't read ContainerRegistry from $project's LocalRegistry profile. $registry" }
    $env:SDK_CONTAINER_INSECURE_REGISTRIES = "$registry".Trim()

    dotnet publish (Join-Path $root "src/$project") -p:PublishProfile=LocalRegistry
    if ($LASTEXITCODE -ne 0) { throw "Publishing $project failed." }
}
