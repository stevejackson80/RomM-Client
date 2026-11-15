# The website. Build from the repository root:  docker build -f src/RommClient.Web/Dockerfile .
# (the Aspire AppHost and deploy/docker-compose.yml both do.)

FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /src

COPY global.json ./
COPY src/RommClient.Contracts/RommClient.Contracts.csproj src/RommClient.Contracts/
COPY src/RommClient.ServiceDefaults/RommClient.ServiceDefaults.csproj src/RommClient.ServiceDefaults/
COPY src/RommClient.Web/RommClient.Web.csproj src/RommClient.Web/
RUN dotnet restore src/RommClient.Web/RommClient.Web.csproj

COPY src/RommClient.Contracts src/RommClient.Contracts
COPY src/RommClient.ServiceDefaults src/RommClient.ServiceDefaults
COPY src/RommClient.Web src/RommClient.Web
RUN dotnet publish src/RommClient.Web/RommClient.Web.csproj --configuration Release --no-restore --output /app

FROM mcr.microsoft.com/dotnet/aspnet:10.0 AS final
WORKDIR /app
COPY --from=build /app .
ENV ASPNETCORE_HTTP_PORTS=8080
EXPOSE 8080
USER $APP_UID
ENTRYPOINT ["dotnet", "RommClient.Web.dll"]
