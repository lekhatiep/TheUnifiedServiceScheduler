# Build from the repository root: docker build -f src/Scheduler.Api/Dockerfile .
FROM mcr.microsoft.com/dotnet/sdk:8.0.428 AS build
WORKDIR /repo

# Restore first so Docker reuses the downloaded packages when only the code changes
COPY Directory.Build.props ./
COPY src/Scheduler.Api/Scheduler.Api.csproj src/Scheduler.Api/
RUN dotnet restore src/Scheduler.Api

COPY src/Scheduler.Api/ src/Scheduler.Api/
RUN dotnet publish src/Scheduler.Api --configuration Release --no-restore --output /app

FROM mcr.microsoft.com/dotnet/aspnet:8.0.34
WORKDIR /app
COPY --from=build /app ./
# Non-root user that comes with the .NET images
USER $APP_UID
EXPOSE 8080
ENTRYPOINT ["dotnet", "Scheduler.Api.dll"]
