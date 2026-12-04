#!/usr/bin/env bash
# Builds the reports API and the website as container images and pushes them to the local Docker registry,
# using each project's LocalRegistry publish profile (src/RommClient.*/Properties/PublishProfiles/LocalRegistry.pubxml).
# The registry's address is read from each project's profile (ContainerRegistry), so the scripts don't change when it moves.
#
#   ./deploy/publish-images.sh
#
# The registry is plain HTTP, so the SDK is told it may use it (for this run only).
set -euo pipefail
root="$(cd "$(dirname "${BASH_SOURCE[0]}")/.." && pwd)"

for project in RommClient.Api RommClient.Web; do
    # MSBuild writes its errors to stdout, so on a failure they are in $registry: show them.
    if ! registry="$(dotnet msbuild "$root/src/$project" -p:PublishProfile=LocalRegistry -getProperty:ContainerRegistry | tr -d '\r')" || [ -z "$registry" ]; then
        echo "Couldn't read ContainerRegistry from $project's LocalRegistry profile. $registry" >&2
        exit 1
    fi
    export SDK_CONTAINER_INSECURE_REGISTRIES="$registry"

    dotnet publish "$root/src/$project" -p:PublishProfile=LocalRegistry
done
