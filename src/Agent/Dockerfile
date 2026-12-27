# Build from the repository root:  docker build -f src/Agent/Dockerfile .
FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /repo
COPY global.json Directory.Build.props ./
COPY src/Agent/Agent.csproj src/Agent/
RUN dotnet restore src/Agent/Agent.csproj
COPY src/Agent/ src/Agent/
RUN dotnet publish src/Agent/Agent.csproj --configuration Release --no-restore --output /out

# Chiseled image: no shell or package manager, and runs as a non-root user.
FROM mcr.microsoft.com/dotnet/aspnet:10.0-noble-chiseled
WORKDIR /app
COPY --from=build /out ./
ENV ASPNETCORE_HTTP_PORTS=8080
EXPOSE 8080
USER $APP_UID
ENTRYPOINT ["dotnet", "Agent.dll"]
