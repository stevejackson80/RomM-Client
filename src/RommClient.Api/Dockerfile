# The reports API. Build from the repository root:  docker build -f src/RommClient.Api/Dockerfile .
# (the Aspire AppHost and deploy/docker-compose.yml both do.)

FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /src

# Project files first, so the restore is cached until a package changes.
COPY global.json ./
COPY src/RommClient.Contracts/RommClient.Contracts.csproj src/RommClient.Contracts/
COPY src/RommClient.ServiceDefaults/RommClient.ServiceDefaults.csproj src/RommClient.ServiceDefaults/
COPY src/RommClient.Api/RommClient.Api.csproj src/RommClient.Api/
RUN dotnet restore src/RommClient.Api/RommClient.Api.csproj

COPY src/RommClient.Contracts src/RommClient.Contracts
COPY src/RommClient.ServiceDefaults src/RommClient.ServiceDefaults
COPY src/RommClient.Api src/RommClient.Api
RUN dotnet publish src/RommClient.Api/RommClient.Api.csproj --configuration Release --no-restore --output /app

FROM mcr.microsoft.com/dotnet/aspnet:10.0 AS final
WORKDIR /app
COPY --from=build /app .
ENV ASPNETCORE_HTTP_PORTS=8080
EXPOSE 8080
USER $APP_UID
ENTRYPOINT ["dotnet", "RommClient.Api.dll"]
