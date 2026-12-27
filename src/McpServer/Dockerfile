# Build from the repository root:  docker build -f src/McpServer/Dockerfile .
FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /repo
COPY global.json Directory.Build.props ./
COPY src/McpServer/McpServer.csproj src/McpServer/
RUN dotnet restore src/McpServer/McpServer.csproj
COPY src/McpServer/ src/McpServer/
RUN dotnet publish src/McpServer/McpServer.csproj --configuration Release --no-restore --output /out
# The chiseled image has no shell and no writable folder, so make one here for the SQLite file.
RUN mkdir /data

# Chiseled image: no shell or package manager, and runs as a non-root user.
FROM mcr.microsoft.com/dotnet/aspnet:10.0-noble-chiseled
WORKDIR /app
COPY --from=build /out ./
COPY --from=build --chown=$APP_UID:$APP_UID /data /data
ENV ASPNETCORE_HTTP_PORTS=8080 \
    LOCALDB_PATH=/data/localdb.sqlite
EXPOSE 8080
USER $APP_UID
ENTRYPOINT ["dotnet", "McpServer.dll"]
