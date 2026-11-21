# build: restore, publish the API and produce a self-contained migrations bundle.
# Runs on the build host's architecture and cross-targets TARGETARCH.
FROM --platform=$BUILDPLATFORM mcr.microsoft.com/dotnet/sdk:10.0 AS build
ARG TARGETARCH
WORKDIR /src

# Restore in its own layer: it only reruns when project or package files change.
COPY global.json dotnet-tools.json Directory.Build.props Directory.Packages.props .editorconfig ./
COPY src/Ticketing.Domain/Ticketing.Domain.csproj                 src/Ticketing.Domain/
COPY src/Ticketing.Application/Ticketing.Application.csproj       src/Ticketing.Application/
COPY src/Ticketing.Infrastructure/Ticketing.Infrastructure.csproj src/Ticketing.Infrastructure/
COPY src/Ticketing.Api/Ticketing.Api.csproj                       src/Ticketing.Api/
RUN --mount=type=cache,id=nuget,target=/root/.nuget/packages \
    dotnet tool restore \
 && dotnet restore src/Ticketing.Api/Ticketing.Api.csproj

COPY src/ src/

# Framework-dependent and architecture-neutral: runs on any aspnet base image.
RUN --mount=type=cache,id=nuget,target=/root/.nuget/packages \
    dotnet publish src/Ticketing.Api/Ticketing.Api.csproj \
        -c Release --no-restore -p:UseAppHost=false -o /out/api

# Self-contained, so the migrator needs no .NET runtime and no SDK.
RUN --mount=type=cache,id=nuget,target=/root/.nuget/packages \
    case "$TARGETARCH" in \
        amd64) rid=linux-x64 ;; \
        arm64) rid=linux-arm64 ;; \
        *) echo "Unsupported TARGETARCH: $TARGETARCH" >&2; exit 1 ;; \
    esac \
 && dotnet ef migrations bundle \
        --project src/Ticketing.Infrastructure \
        --configuration Release --self-contained -r "$rid" \
        --output /out/efbundle

# migrator: applies pending migrations once and exits.
FROM mcr.microsoft.com/dotnet/runtime-deps:10.0 AS migrator
WORKDIR /app
COPY --from=build /out/efbundle ./efbundle
USER $APP_UID
# A shell form is needed to expand the connection string from the environment.
ENTRYPOINT ["/bin/sh", "-c", "exec ./efbundle --connection \"$ConnectionStrings__Db\""]

# runtime: the API on a chiseled image, non-root, no shell, port 8080.
# Last stage, so it is the default target.
FROM mcr.microsoft.com/dotnet/aspnet:10.0-noble-chiseled AS runtime
WORKDIR /app
COPY --from=build /out/api ./
USER $APP_UID
EXPOSE 8080
ENTRYPOINT ["dotnet", "Ticketing.Api.dll"]
