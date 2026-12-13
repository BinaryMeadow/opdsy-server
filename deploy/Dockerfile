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

FROM mcr.microsoft.com/dotnet/aspnet:10.0-noble-chiseled-extra AS aspnet

# Re-cut the Ubuntu slices of aspnet:10.0-noble-chiseled-extra from the current
# archive so security fixes land without waiting for Microsoft to rebuild the
# base, keeping the chisel manifest and dpkg status in step for scanners.
FROM --platform=$BUILDPLATFORM buildpack-deps:noble-curl AS runtime-rootfs
ARG BUILDARCH
ARG TARGETARCH
RUN apt-get update \
 && apt-get install -y --no-install-recommends file \
 && rm -rf /var/lib/apt/lists/*
RUN case "$BUILDARCH" in \
      amd64) chisel_sha384=f8ba3f3d04165b50d91aae7eb3bcaca2a714f1877d2af005989617937cf2e375ab30d4a50b1308263e61a61ecb79de5c ;; \
      arm64) chisel_sha384=90d2f15242594a20d634a66ed7a2bee7586cfd83498f42b284ca2dcb6ccd29772230172604881e168b5fc12ffd8dda91 ;; \
      *) echo "Unsupported build architecture $BUILDARCH" >&2; exit 1 ;; \
    esac \
 && curl --fail --show-error --location --output chisel.tar.gz \
      "https://github.com/canonical/chisel/releases/download/v1.5.0/chisel_v1.5.0_linux_${BUILDARCH}.tar.gz" \
 && echo "$chisel_sha384  chisel.tar.gz" | sha384sum -c - \
 && tar --gzip --extract --no-same-owner --file chisel.tar.gz --directory /usr/bin/ chisel \
 && rm chisel.tar.gz \
 && curl --fail --show-error --location --output /usr/bin/chisel-wrapper \
      https://raw.githubusercontent.com/canonical/rocks-toolbox/v1.2.1/chisel-wrapper \
 && echo "6186db1e6a9cfb157e3a256a1eff26ba144096b02d4249eba9ac5d6681a646b9  /usr/bin/chisel-wrapper" | sha256sum -c - \
 && chmod 755 /usr/bin/chisel-wrapper
COPY --from=aspnet /etc/passwd /etc/group /rootfs/etc/
RUN mkdir -p /rootfs/var/lib/dpkg \
 && chisel-wrapper --generate-dpkg-status /rootfs/var/lib/dpkg/status -- \
      --release ubuntu-24.04 --arch "$TARGETARCH" --root /rootfs \
      base-files_base \
      base-files_chisel \
      base-files_release-info \
      ca-certificates_data \
      libc6_libs \
      libgcc-s1_libs \
      libicu74_libs \
      libssl3t64_libs \
      libstdc++6_libs \
      tzdata-legacy_zoneinfo \
      tzdata_zoneinfo \
 && install --directory --mode 0755 --owner 1654 --group 1654 /rootfs/home/app \
 && ln -s /usr/share/dotnet/dotnet /rootfs/usr/bin/dotnet

FROM scratch
ARG OPDSY_VERSION=1.0.0
COPY --from=runtime-rootfs /rootfs /
COPY --from=runtime-rootfs --chown=1654:1654 /rootfs/home/app /home/app
COPY --from=aspnet /usr/share/dotnet /usr/share/dotnet
ENV APP_UID=1654 \
    ASPNETCORE_HTTP_PORTS=8080 \
    DOTNET_RUNNING_IN_CONTAINER=true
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
