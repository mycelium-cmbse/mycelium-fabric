FROM mcr.microsoft.com/dotnet/sdk:10.0-noble AS build

WORKDIR /src

COPY Nuget.Config Directory.Packages.props Directory.Build.targets ./
COPY Mycelium.Fabric.Common/ ./Mycelium.Fabric.Common/
COPY Mycelium.Fabric.ConcurrentServer/ ./Mycelium.Fabric.ConcurrentServer/

RUN dotnet restore Mycelium.Fabric.ConcurrentServer/Mycelium.Fabric.ConcurrentServer.csproj --configfile Nuget.Config

RUN dotnet publish Mycelium.Fabric.ConcurrentServer/Mycelium.Fabric.ConcurrentServer.csproj \
    --configuration Release \
    --no-restore \
    --output /app/publish \
    /p:UseAppHost=false

FROM mcr.microsoft.com/dotnet/aspnet:10.0-noble AS final

RUN apt-get update \
    && DEBIAN_FRONTEND=noninteractive apt-get install --yes --no-install-recommends --only-upgrade libc6 libc-bin \
    && rm -rf /var/lib/apt/lists/*

WORKDIR /app

COPY LICENSE NOTICE ./
COPY --from=build /app/publish .

EXPOSE 8080

USER $APP_UID

ENTRYPOINT ["dotnet", "Mycelium.Fabric.ConcurrentServer.dll"]
