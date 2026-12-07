# syntax=docker/dockerfile:1

FROM --platform=$BUILDPLATFORM node:26.14.0-bookworm-slim AS admin-ui
WORKDIR /web/admin
COPY web/admin/package.json web/admin/package-lock.json web/admin/.npmrc ./
RUN npm ci --ignore-scripts
COPY web/admin/ ./
RUN npm run build

FROM --platform=$BUILDPLATFORM mcr.microsoft.com/dotnet/sdk:10.0.404-noble AS build
ARG OPDSY_BRANDING=placeholder
ARG OPDSY_VERSION=1.0.0
ARG TARGETARCH
WORKDIR /src
COPY global.json Directory.Build.props Directory.Packages.props CodeMetricsConfig.txt .editorconfig CHANGELOG.md ./
COPY branding/ branding/
COPY src/ src/
COPY --from=admin-ui /web/admin/dist/ web/admin/dist/
RUN dotnet restore src/Opdsy.Server.Host/Opdsy.Server.Host.csproj --locked-mode
RUN dotnet publish src/Opdsy.Server.Host/Opdsy.Server.Host.csproj \
      --configuration Release --no-restore --output /out/app \
      -p:OpdsyBranding=${OPDSY_BRANDING} -p:Version=${OPDSY_VERSION} -p:UseAppHost=false \
 && case "$TARGETARCH" in amd64) rid=linux-x64 ;; arm64) rid=linux-arm64 ;; *) echo "Unsupported architecture $TARGETARCH" >&2; exit 1 ;; esac \
 && test -f "/out/app/runtimes/$rid/native/libpdfium.so" \
 && test -f "/out/app/runtimes/$rid/native/libSkiaSharp.so" \
 && test -f "/out/app/runtimes/$rid/native/libe_sqlite3.so" \
 && test -f "/out/app/runtimes/$rid/native/libonnxruntime.so" \
 && test -f /out/app/wwwroot/admin/index.html \
 && find /out/app/runtimes -mindepth 1 -maxdepth 1 ! -name "$rid" -exec rm -rf {} + \
 && mkdir -p /out/config /out/books

FROM mcr.microsoft.com/dotnet/aspnet:10.0-noble-chiseled-extra
ARG OPDSY_VERSION=1.0.0
LABEL org.opencontainers.image.title="OPDSy Server" \
      org.opencontainers.image.description="Standards-conformant OPDS 2.0 server" \
      org.opencontainers.image.source="https://github.com/BinaryMeadow/opdsy-server" \
      org.opencontainers.image.licenses="Apache-2.0" \
      org.opencontainers.image.version="${OPDSY_VERSION}"
WORKDIR /app
COPY --from=build /out/app ./
COPY LICENSE NOTICE TRADEMARKS.md THIRD-PARTY-NOTICES.md ./
COPY --from=build --chown=$APP_UID:$APP_UID /out/config /config
COPY --from=build /out/books /books
ENV Opdsy__Port=8080 \
    Opdsy__ConfigDirectory=/config \
    Opdsy__BooksDirectory=/books \
    DOTNET_gcServer=0 \
    DOTNET_GCConserveMemory=7
USER $APP_UID
EXPOSE 8080
VOLUME ["/config"]
HEALTHCHECK --interval=30s --timeout=5s --start-period=20s --retries=3 \
  CMD ["dotnet", "/app/Opdsy.Server.Host.dll", "healthcheck"]
ENTRYPOINT ["dotnet", "/app/Opdsy.Server.Host.dll"]
