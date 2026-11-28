# FleetDesk: multi-stage build. The SDK image compiles, the small ASP.NET runtime image runs as a non-root user.
FROM mcr.microsoft.com/dotnet/sdk:8.0 AS build
WORKDIR /src
COPY global.json FleetDesk.sln ./
COPY src/FleetDesk.Api/FleetDesk.Api.csproj src/FleetDesk.Api/
RUN dotnet restore src/FleetDesk.Api/FleetDesk.Api.csproj
COPY src/ src/
RUN dotnet publish src/FleetDesk.Api/FleetDesk.Api.csproj -c Release -o /app --no-restore

FROM mcr.microsoft.com/dotnet/aspnet:8.0
WORKDIR /app
COPY --from=build /app .
# SQLite lives on /data so it can be kept on a volume. The image's built-in "app" user owns it.
RUN mkdir -p /data && chown "$APP_UID" /data
ENV ASPNETCORE_URLS=http://+:8080 \
    ConnectionStrings__Fleet="Data Source=/data/fleetdesk.db" \
    DOTNET_CLI_TELEMETRY_OPTOUT=1
USER $APP_UID
EXPOSE 8080
VOLUME ["/data"]
ENTRYPOINT ["dotnet", "FleetDesk.Api.dll"]
