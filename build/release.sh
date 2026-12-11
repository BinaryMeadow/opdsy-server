#!/usr/bin/env bash
set -euo pipefail
cd "$(dirname "$0")/.."

OFFICIAL_REPOSITORY="BinaryMeadow/opdsy-server"
OFFICIAL_IMAGE="ghcr.io/binarymeadow/opdsy-server"
DRY_RUN_IMAGE="opdsy-server-dry-run"
RIDS=(linux-x64 linux-arm64 osx-x64 osx-arm64 win-x64)
export OPDSY_LOCKED_RESTORE=true
export DOTNET_CLI_TELEMETRY_OPTOUT=1

usage() {
  echo "Usage: build/release.sh <version> [--dry-run | --publish] [--branding opdsy|placeholder] [--skip-image]" >&2
  echo "  --dry-run   build every artefact locally; push nothing and create no tags (default)" >&2
  echo "  --publish   push the image to GHCR and tag the release; official repository only" >&2
  exit 2
}

step() { printf '\n==> %s\n' "$1"; }
fail() { echo "release: $1" >&2; exit 1; }
warn() { echo "warning: $1" >&2; }

MIN_FREE_GB="${OPDSY_RELEASE_MIN_FREE_GB:-15}"
KEEP_CACHE_GB="${OPDSY_RELEASE_KEEP_CACHE_GB:-5}"
SOURCE_LABEL="org.opencontainers.image.source=https://github.com/$OFFICIAL_REPOSITORY"

# A container's root filesystem lives on Docker's data disk, so its free space is what
# images and the BuildKit cache can still use, whether Docker runs in colima, Docker
# Desktop or natively on Linux.
docker_free_kb() {
  docker run --rm --network none alpine:3 df -Pk / 2>/dev/null | awk 'NR == 2 { print $4 }'
}

check_docker_space() {
  [[ "$MIN_FREE_GB" =~ ^[0-9]+$ ]] || fail "OPDSY_RELEASE_MIN_FREE_GB must be a whole number of GB (it is '$MIN_FREE_GB')."
  local free_kb free_gb
  free_kb="$(docker_free_kb || true)"
  if [[ ! "$free_kb" =~ ^[0-9]+$ ]]; then
    warn "could not measure Docker's free disk space; continuing without the check."
    return
  fi
  free_gb=$((free_kb / 1024 / 1024))
  echo "Docker has $free_gb GB free (at least $MIN_FREE_GB GB needed)."
  if ((free_gb < MIN_FREE_GB)); then
    fail "Docker has only $free_gb GB free and the image build needs at least $MIN_FREE_GB GB.
Free space by trimming the BuildKit cache and removing dry-run images:
  docker buildx prune -f --max-used-space ${KEEP_CACHE_GB}gb
  docker image rm \$(docker image ls -q $DRY_RUN_IMAGE)
See what else uses space with 'docker system df', or give the Docker VM a bigger disk (for example 'colima stop && colima start --disk 80').
Set OPDSY_RELEASE_MIN_FREE_GB to change the threshold, or use --skip-image."
  fi
}

# Removes opdsy-server images other than the given ID: dry-run tags, and untagged images
# left behind when a tag moved to a newer build. Nothing else is touched.
remove_old_images() {
  local keep="$1" id ref
  while read -r id ref; do
    [[ -n "$id" && "$id" != "$keep" ]] || continue
    if docker image rm "$ref" >/dev/null 2>&1; then
      echo "Removed $ref"
    else
      warn "could not remove $ref (is a container using it?)."
    fi
  done < <(
    docker image ls --no-trunc --format '{{.ID}} {{.Repository}}:{{.Tag}}' "$DRY_RUN_IMAGE"
    docker image ls --no-trunc --filter dangling=true --filter "label=$SOURCE_LABEL" --format '{{.ID}} {{.ID}}'
  )
}

prune_build_cache() {
  [[ "$KEEP_CACHE_GB" =~ ^[0-9]+$ ]] || { warn "OPDSY_RELEASE_KEEP_CACHE_GB must be a whole number of GB; skipping the cache prune."; return; }
  local limit=(--keep-storage "${KEEP_CACHE_GB}gb")
  if grep -q -- '--max-used-space' < <(docker buildx prune --help 2>/dev/null); then limit=(--max-used-space "${KEEP_CACHE_GB}gb"); fi
  docker buildx prune -f "${limit[@]}" | tail -1 || warn "could not prune the BuildKit cache."
}

VERSION="${1:-}"
[[ -n "$VERSION" && "$VERSION" != --* ]] || usage
shift
MODE="dry-run"
BRANDING=""
SKIP_IMAGE=false
while [[ $# -gt 0 ]]; do
  case "$1" in
    --dry-run) MODE="dry-run" ;;
    --publish) MODE="publish" ;;
    --branding) BRANDING="${2:-}"; shift ;;
    --skip-image) SKIP_IMAGE=true ;;
    *) usage ;;
  esac
  shift
done

SEMVER='^(0|[1-9][0-9]*)\.(0|[1-9][0-9]*)\.(0|[1-9][0-9]*)(-[0-9A-Za-z-]+(\.[0-9A-Za-z-]+)*)?(\+[0-9A-Za-z-]+(\.[0-9A-Za-z-]+)*)?$'
[[ "$VERSION" =~ $SEMVER ]] || fail "'$VERSION' is not a semantic version (for example 1.4.0 or 1.5.0-rc.1)."
MAJOR="${BASH_REMATCH[1]}"
MINOR="${BASH_REMATCH[2]}"
PRERELEASE="${BASH_REMATCH[4]}"

ORIGIN="$(git remote get-url origin 2>/dev/null || true)"
OFFICIAL=false
shopt -s nocasematch
if [[ "$ORIGIN" =~ ^(https://|ssh://git@|git@)github\.com[:/]${OFFICIAL_REPOSITORY}(\.git)?/?$ ]]; then OFFICIAL=true; fi
shopt -u nocasematch

if [[ -z "$BRANDING" ]]; then
  if [[ "$OFFICIAL" == true ]]; then BRANDING="opdsy"; else BRANDING="placeholder"; fi
fi
case "$BRANDING" in
  opdsy)
    [[ "$OFFICIAL" == true ]] || fail "the OPDSy branding is reserved for official builds from github.com/$OFFICIAL_REPOSITORY (origin is '${ORIGIN:-none}'). Use --branding placeholder; see TRADEMARKS.md." ;;
  placeholder) ;;
  *) fail "unknown branding '$BRANDING'." ;;
esac

if [[ "$MODE" == "publish" ]]; then
  [[ "$OFFICIAL" == true ]] || fail "publishing is only possible from github.com/$OFFICIAL_REPOSITORY."
  [[ -z "$(git status --porcelain)" ]] || fail "the working tree has uncommitted changes."
  ! git rev-parse -q --verify "refs/tags/v$VERSION" >/dev/null || fail "tag v$VERSION already exists."
  IMAGE="${OPDSY_IMAGE:-$OFFICIAL_IMAGE}"
else
  IMAGE="$DRY_RUN_IMAGE"
fi

TAGS=("$VERSION")
if [[ -z "$PRERELEASE" ]]; then TAGS+=("$MAJOR.$MINOR" "latest"); fi
COMMIT="$(git rev-parse HEAD 2>/dev/null || echo unknown)"
DIRTY="$([[ -n "$(git status --porcelain 2>/dev/null || true)" ]] && echo true || echo false)"
OUT="$PWD/artifacts/release/$VERSION"
rm -rf "$OUT"
mkdir -p "$OUT/build"

echo "Version $VERSION, mode $MODE, branding $BRANDING, official repository $OFFICIAL."
echo "Image tags: $(printf "$IMAGE:%s " "${TAGS[@]}")"

if [[ "$SKIP_IMAGE" == false ]]; then
  step "Docker disk space"
  check_docker_space
fi

step "Release notes from CHANGELOG.md"
node - "$VERSION" "$MODE" "$OUT/RELEASE-NOTES.md" <<'EOF'
const fs = require('fs');
const [version, mode, output] = process.argv.slice(2);
const lines = fs.readFileSync('CHANGELOG.md', 'utf8').split('\n');
const find = (name) => lines.findIndex((line) => line.startsWith(`## [${name}]`));
let start = find(version);
if (start < 0) {
  if (mode === 'publish') {
    console.error(`release: CHANGELOG.md has no "## [${version}]" section.`);
    process.exit(1);
  }
  console.warn(`warning: CHANGELOG.md has no "## [${version}]" section; using [Unreleased] for the dry run.`);
  start = find('Unreleased');
}
const end = lines.findIndex((line, index) => index > start && line.startsWith('## ['));
const body = lines.slice(start + 1, end < 0 ? undefined : end).join('\n').trim();
fs.writeFileSync(output, `# OPDSy Server ${version}\n\n${body}\n`);
console.log(`Wrote ${output}.`);
EOF

step "Admin UI"
npm --prefix web/admin ci --ignore-scripts --no-audit --no-fund >/dev/null
npm --prefix web/admin run build >/dev/null
echo "ok"

step "Build, third-party notices and SBOM"
dotnet build src/Opdsy.Server.Host --configuration Release -p:OpdsyBranding="$BRANDING" -p:Version="$VERSION" >/dev/null
dotnet run build/third-party-notices.cs -- --check
dotnet run build/third-party-notices.cs -- --sbom "$OUT/opdsy-server-$VERSION.spdx.json" --version "$VERSION"

step "Self-contained builds"
for rid in "${RIDS[@]}"; do
  name="opdsy-server-$VERSION-$rid"
  dotnet publish src/Opdsy.Server.Host --configuration Release --runtime "$rid" --self-contained \
    -p:OpdsyBranding="$BRANDING" -p:Version="$VERSION" --output "$OUT/build/$name" >/dev/null
  cp LICENSE NOTICE TRADEMARKS.md THIRD-PARTY-NOTICES.md "$OUT/build/$name/"
  [[ -f "$OUT/build/$name/wwwroot/admin/index.html" ]] || fail "$rid build has no admin UI."
  if [[ "$rid" == win-* ]]; then
    (cd "$OUT/build" && zip -qr "$OUT/$name.zip" "$name")
  else
    tar -C "$OUT/build" -czf "$OUT/$name.tar.gz" "$name"
  fi
  echo "$name"
done

if [[ "$BRANDING" == "placeholder" ]]; then
  step "Branding: placeholder builds contain no OPDSy assets"
  brand_hashes="$(shasum -a 256 branding/opdsy/* | cut -d' ' -f1)"
  leaks="$(find "$OUT/build" -type f -exec shasum -a 256 {} + | cut -d' ' -f1 | grep -Fx -f <(echo "$brand_hashes") || true)"
  [[ -z "$leaks" ]] || fail "OPDSy brand assets found in a placeholder build."
  echo "ok"
fi

case "$(uname -s)-$(uname -m)" in
  Darwin-arm64) native="osx-arm64" ;;
  Darwin-x86_64) native="osx-x64" ;;
  Linux-x86_64) native="linux-x64" ;;
  Linux-aarch64) native="linux-arm64" ;;
  *) native="" ;;
esac
if [[ -n "$native" ]]; then
  step "Smoke test of the $native build"
  smoke="$OUT/smoke"
  mkdir -p "$smoke/config" "$smoke/books" "$smoke/secrets"
  port="$(node -e 'const s=require("net").createServer().listen(0,()=>{console.log(s.address().port);s.close()})')"
  Opdsy__Port="$port" Opdsy__ConfigDirectory="$smoke/config" Opdsy__BooksDirectory="$smoke/books" \
    Opdsy__SecretsDirectory="$smoke/secrets" Opdsy__Scanning__WatcherEnabled=false \
    "$OUT/build/opdsy-server-$VERSION-$native/Opdsy.Server.Host" >"$smoke/server.log" 2>&1 &
  smoke_pid=$!
  ready=false
  for _ in $(seq 1 60); do
    if curl -fsS "http://127.0.0.1:$port/health/ready" >/dev/null 2>&1; then ready=true; break; fi
    sleep 0.5
  done
  kill "$smoke_pid" 2>/dev/null || true
  wait "$smoke_pid" 2>/dev/null || true
  [[ "$ready" == true ]] || { cat "$smoke/server.log"; fail "the $native build did not become ready."; }
  rm -rf "$smoke"
  echo "ok"
fi
rm -rf "$OUT/build"

IMAGE_ID=""
if [[ "$SKIP_IMAGE" == false ]]; then
  step "Container image"
  tag_args=()
  for tag in "${TAGS[@]}"; do tag_args+=(--tag "$IMAGE:$tag"); done
  build_args=(--file deploy/Dockerfile --build-arg "OPDSY_BRANDING=$BRANDING" --build-arg "OPDSY_VERSION=$VERSION"
    --label "org.opencontainers.image.revision=$COMMIT" "${tag_args[@]}")
  attestations=false
  if docker buildx build --help 2>/dev/null | grep -q -- '--provenance'; then attestations=true; fi
  if [[ "$MODE" == "publish" ]]; then
    [[ "$attestations" == true ]] || fail "this docker buildx cannot attach SBOM and provenance attestations; upgrade buildx before publishing."
    docker buildx build "${build_args[@]}" --platform linux/amd64,linux/arm64 \
      --provenance=mode=max --sbom=true --push .
  else
    if [[ "$attestations" == false ]]; then
      echo "warning: docker buildx $(docker buildx version | awk '{print $2}') cannot create attestations; the dry run records local provenance only." >&2
    fi
    docker buildx build "${build_args[@]}" --load . >"$OUT/image-build.log" 2>&1 || { tail -40 "$OUT/image-build.log"; fail "the image build failed."; }
    IMAGE_ID="$(docker image inspect --format '{{.Id}}' "$IMAGE:$VERSION")"
    echo "Loaded $IMAGE_ID as $(printf "$IMAGE:%s " "${TAGS[@]}")"
    step "Clean up older dry-run images"
    remove_old_images "$IMAGE_ID"
  fi
fi

step "Checksums and provenance"
(cd "$OUT" && shasum -a 256 ./*.tar.gz ./*.zip ./*.spdx.json RELEASE-NOTES.md | sed 's| \./| |' >SHA256SUMS)
node - "$OUT" "$VERSION" "$MODE" "$BRANDING" "$COMMIT" "$DIRTY" "${ORIGIN:-}" "$IMAGE" "$IMAGE_ID" "${TAGS[@]}" <<'EOF'
const fs = require('fs');
const { execSync } = require('child_process');
const [out, version, mode, branding, commit, dirty, origin, image, imageId, ...tags] = process.argv.slice(2);
const tool = (command) => { try { return execSync(command, { encoding: 'utf8' }).trim(); } catch { return null; } };
const subjects = fs.readFileSync(`${out}/SHA256SUMS`, 'utf8').trim().split('\n').map((line) => {
  const [digest, name] = line.split(/\s+/);
  return { name, digest: { sha256: digest } };
});
const provenance = {
  _type: 'https://in-toto.io/Statement/v1',
  subject: subjects,
  predicateType: 'https://slsa.dev/provenance/v1',
  predicate: {
    buildDefinition: {
      buildType: 'https://github.com/BinaryMeadow/opdsy-server/build/release.sh',
      externalParameters: { version, mode, branding, imageTags: tags.map((tag) => `${image}:${tag}`) },
      resolvedDependencies: [{ uri: origin || 'local', digest: { gitCommit: commit }, annotations: { dirty: dirty === 'true' } }],
    },
    runDetails: {
      builder: { id: 'local-workstation', version: { dotnet: tool('dotnet --version'), node: process.version, buildx: tool('docker buildx version') } },
      metadata: { startedOn: new Date().toISOString(), imageId: imageId || null },
    },
  },
};
fs.writeFileSync(`${out}/provenance.intoto.json`, `${JSON.stringify(provenance, null, 2)}\n`);
console.log(`Wrote ${out}/provenance.intoto.json and SHA256SUMS.`);
EOF

if [[ "$MODE" == "publish" ]]; then
  step "Tag"
  git tag -a "v$VERSION" -m "OPDSy Server $VERSION"
  git push origin "v$VERSION"
  if [[ "$SKIP_IMAGE" == false ]]; then
    step "Clean up Docker"
    remove_old_images ""
    prune_build_cache
  fi
  echo "Create the GitHub release with: gh release create v$VERSION --notes-file '$OUT/RELEASE-NOTES.md' $OUT/*.tar.gz $OUT/*.zip $OUT/*.spdx.json $OUT/provenance.intoto.json $OUT/SHA256SUMS"
else
  step "Dry run complete"
  echo "Artefacts are in $OUT. Nothing was pushed and no tags were created."
fi
ls -1 "$OUT"
