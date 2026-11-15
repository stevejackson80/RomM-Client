#!/usr/bin/env bash
# Builds the reports API and the website as container images and pushes them to the local Docker registry (192.168.2.254:5000),
# using each project's LocalRegistry publish profile (src/RommClient.*/Properties/PublishProfiles/LocalRegistry.pubxml).
#
#   ./deploy/publish-images.sh
#
# The registry is plain HTTP, so the SDK is told it may use it (for this run only).
set -euo pipefail
export SDK_CONTAINER_INSECURE_REGISTRIES=192.168.2.254:5000
root="$(cd "$(dirname "${BASH_SOURCE[0]}")/.." && pwd)"

for project in RommClient.Api RommClient.Web; do
    dotnet publish "$root/src/$project" -p:PublishProfile=LocalRegistry
done
