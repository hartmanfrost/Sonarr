# Sonarr image for the ash cluster: upstream v4.0.16.2946 plus the anime
# full-season-pack episode-search fix (upstream PR hartmanfrost/Sonarr ->
# Sonarr/Sonarr) and the cumulative-pack gap filling. Built by
# .github/workflows/ash-image.yml. Build stages run natively (BUILDPLATFORM),
# backend cross-publishes to linux-x64.
ARG SONARR_VERSION=4.0.16.2946

FROM --platform=$BUILDPLATFORM node:20-bookworm AS frontend
WORKDIR /build
COPY package.json yarn.lock tsconfig.json ./
COPY frontend ./frontend
RUN yarn install --frozen-lockfile --network-timeout 120000
RUN yarn run build --env production

FROM --platform=$BUILDPLATFORM mcr.microsoft.com/dotnet/sdk:6.0 AS backend
ARG SONARR_VERSION
WORKDIR /build
# Root .editorconfig carries the StyleCop severity overrides; Logo/ is embedded
# as a resource by NzbDrone.Core.
COPY .editorconfig ./
COPY Logo ./Logo
COPY src ./src
# The version is stamped like upstream's build.sh does (it sed-edits the same two
# properties of src/Directory.Build.props). Unstamped, the assembly version is
# 10.0.0.*, which Sonarr treats as a development build (RuntimeInfo.IsProduction
# is false when Major >= 10 or Revision > 10000): HTTP requests stop following
# redirects, Sentry and analytics are forced on and console logs are not
# cleansed. The configuration "ash" makes the release 4.0.16.2946-ash. Both
# publishes are stamped: Sonarr.Mono rebuilds Sonarr.Common into the same folder.
RUN --mount=type=cache,target=/root/.nuget \
    dotnet publish src/NzbDrone.Console/Sonarr.Console.csproj \
      -c Release -f net6.0 -r linux-x64 --self-contained \
      -p:SolutionDir=/build/src/ \
      -p:Platform=Posix \
      -p:AssemblyVersion=${SONARR_VERSION} \
      -p:AssemblyConfiguration=ash \
      -o /build/publish \
    # Sonarr.Mono is loaded dynamically by name on POSIX, publish it alongside
    && dotnet publish src/NzbDrone.Mono/Sonarr.Mono.csproj \
      -c Release -f net6.0 -r linux-x64 --self-contained \
      -p:SolutionDir=/build/src/ \
      -p:Platform=Posix \
      -p:AssemblyVersion=${SONARR_VERSION} \
      -p:AssemblyConfiguration=ash \
      -o /build/publish

FROM mcr.microsoft.com/dotnet/runtime-deps:6.0-bookworm-slim
ARG SONARR_VERSION
LABEL org.opencontainers.image.source="https://github.com/hartmanfrost/Sonarr" \
      org.opencontainers.image.version="${SONARR_VERSION}-ash"
RUN apt-get update \
    && apt-get install -y --no-install-recommends libsqlite3-0 libicu72 curl ca-certificates mediainfo \
    && rm -rf /var/lib/apt/lists/*
WORKDIR /app
COPY --from=backend /build/publish ./bin
COPY --from=frontend /build/_output/UI ./bin/UI
# The cluster runs this image as nobody. ffprobe arrives from its NuGet package
# as 0744 and publish keeps the mode, so as non-root every media analysis failed
# with "Permission denied". a+rX grants execute only where some bit already had it.
RUN chmod -R a+rX /app
# package_info tells Sonarr how it was installed: UpdateMethod=docker turns the
# built-in updater off (the image is replaced, never updated in place) and Branch
# is the default update branch. It must sit next to a directory named bin, or
# Sonarr ignores it. Declared last so a new commit only rebuilds this layer.
ARG SOURCE_COMMIT=local
RUN printf 'UpdateMethod=docker\nBranch=main\nPackageVersion=%s-ash.%s\nPackageAuthor=[hartmanfrost](https://github.com/hartmanfrost/Sonarr)\n' \
      "${SONARR_VERSION}" "$(echo "${SOURCE_COMMIT}" | cut -c1-7)" > /app/package_info
LABEL org.opencontainers.image.revision="${SOURCE_COMMIT}"
EXPOSE 8989
VOLUME /config
ENTRYPOINT ["/app/bin/Sonarr", "-nobrowser", "-data=/config"]
