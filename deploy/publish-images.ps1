# Builds the reports API and the website as container images and pushes them to the local Docker registry (192.168.2.254:5000),
# using each project's LocalRegistry publish profile (src/RommClient.*/Properties/PublishProfiles/LocalRegistry.pubxml).
#
#   ./deploy/publish-images.ps1
#
# The registry is plain HTTP, so the SDK is told it may use it (for this run only).

$ErrorActionPreference = 'Stop'
$env:SDK_CONTAINER_INSECURE_REGISTRIES = '192.168.2.254:5000'
$root = Split-Path -Parent $PSScriptRoot

foreach ($project in 'RommClient.Api', 'RommClient.Web') {
    dotnet publish (Join-Path $root "src/$project") -p:PublishProfile=LocalRegistry
    if ($LASTEXITCODE -ne 0) { throw "Publishing $project failed." }
}
