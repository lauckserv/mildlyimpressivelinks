# syntax=docker/dockerfile:1

FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
ENV MILDLY_IMAGE_BUILD=true \
    DOTNET_CLI_TELEMETRY_OPTOUT=1 \
    DOTNET_NOLOGO=1
WORKDIR /src

# Restore first so the package layer is cached across source changes.
COPY Directory.Build.props ./
COPY src/MildlyImpressive.Web/MildlyImpressive.Web.csproj src/MildlyImpressive.Web/
RUN dotnet restore src/MildlyImpressive.Web/MildlyImpressive.Web.csproj

COPY src/ src/
# Restore again now that .razor files are present: the SDK only adds the Blazor framework
# assets (blazor.web.js) when it can see components. Packages are already cached, so this is quick.
RUN dotnet publish src/MildlyImpressive.Web/MildlyImpressive.Web.csproj -c Release -o /app /p:UseAppHost=false

# Writable mount point for uploaded images, owned by the non-root app user (uid 1654).
RUN mkdir -p /data/media

FROM mcr.microsoft.com/dotnet/aspnet:10.0-noble-chiseled AS runtime
WORKDIR /app
COPY --from=build /app .
COPY --from=build --chown=1654:1654 /data /data

ENV ASPNETCORE_HTTP_PORTS=8080 \
    Media__Path=/data/media \
    DOTNET_gcServer=0

USER 1654
EXPOSE 8080
VOLUME ["/data/media"]

# Pass --migrate to apply database migrations and exit (used as a Kubernetes init container).
ENTRYPOINT ["dotnet", "MildlyImpressive.Web.dll"]
