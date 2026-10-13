#!/usr/bin/env bash
set -euo pipefail
cd "$(dirname "$0")"

export OPDSY_LOCKED_RESTORE=true
export DOTNET_CLI_TELEMETRY_OPTOUT=1
ARTIFACTS="artifacts"
SAMPLE_BOOKS=73
SAMPLE_MEDIA_TYPES="application/epub+zip,application/pdf,application/vnd.amazon.ebook,application/x-mobipocket-ebook,application/x-fictionbook+xml,text/markdown,text/plain,application/vnd.comicbook+zip,application/vnd.comicbook-rar,application/x-cb7,application/x-cbt,audio/mpeg,audio/mp4"
SERVER_PID=""
WORK_DIR="$PWD/$ARTIFACTS/verify-work"
rm -rf "$WORK_DIR"
mkdir -p "$WORK_DIR"

cleanup() {
  if [[ -n "$SERVER_PID" ]]; then kill "$SERVER_PID" 2>/dev/null || true; fi
  rm -rf "$WORK_DIR"
}
trap cleanup EXIT

wait_for_library() {
  local scanned=0
  for _ in $(seq 1 120); do
    scanned="$(printf 'user = "%s:%s"\n' "$admin_user" "$admin_password" | curl -fs -K - "http://127.0.0.1:$port/opds/v2/folders" 2>/dev/null | node -e '
      let s = ""; process.stdin.on("data", d => s += d).on("end", () => {
        try { console.log(JSON.parse(s).navigation.reduce((n, e) => n + e.properties.numberOfItems, 0)); } catch { console.log(0); }
      });' || true)"
    [[ "$scanned" == "$SAMPLE_BOOKS" ]] && return 0
    kill -0 "$SERVER_PID" 2>/dev/null || { cat "$1" >&2; exit 1; }
    sleep 0.5
  done
  echo "The sample library was not scanned in time ($scanned of $SAMPLE_BOOKS)." >&2
  cat "$1" >&2
  exit 1
}

step() { printf '\n\033[1m==> %s\033[0m\n' "$1"; }

step "Restore (locked)"
dotnet tool restore >/dev/null
dotnet restore Opdsy.Server.slnx --locked-mode
[[ -d node_modules ]] || npm ci --ignore-scripts
node -e 'const [a, b] = process.versions.node.split(".").map(Number); if (a < 22 || (a === 22 && b < 12)) { console.error("Node.js 22.12 or later is required for the admin interface."); process.exit(1); }'
npm --prefix web/admin ci --ignore-scripts
npm --prefix web/admin exec -- playwright install chromium

step "Admin UI lint, unit tests and build"
npm --prefix web/admin run lint
npm --prefix web/admin test
npm --prefix web/admin run build

step "Formatting"
dotnet format Opdsy.Server.slnx --verify-no-changes --no-restore

step "Build with analysers"
dotnet build Opdsy.Server.slnx --configuration Release --no-restore

step "Model and migrations in sync"
dotnet ef migrations has-pending-model-changes \
  --project src/Opdsy.Server.Data --startup-project src/Opdsy.Server.Host \
  --configuration Release --no-build

step "Fixture register"
dotnet run build/fixture-register.cs -- tests/fixtures

step "Third-party notices are up to date"
dotnet run build/third-party-notices.cs -- --check

step "Tests with coverage"
rm -rf "$ARTIFACTS/test-results"
dotnet test --solution Opdsy.Server.slnx --configuration Release --no-build \
  --results-directory "$ARTIFACTS/test-results" \
  -- --coverlet --coverlet-output-format cobertura --coverlet-exclude-by-file "**/Migrations/*.cs"
dotnet run build/coverage-gate.cs -- "$ARTIFACTS/test-results"

step "Branding: placeholder build contains no OPDSy assets"
dotnet publish src/Opdsy.Server.Host --configuration Release --no-restore \
  --output "$WORK_DIR/publish" -p:OpdsyBranding=placeholder -p:UseAppHost=false >/dev/null
brand_hashes="$(shasum -a 256 branding/opdsy/* | cut -d' ' -f1)"
leaks="$(find "$WORK_DIR/publish" -type f -exec shasum -a 256 {} + | cut -d' ' -f1 | grep -Fx -f <(echo "$brand_hashes") || true)"
if [[ -n "$leaks" ]]; then echo "OPDSy brand assets found in a placeholder build." >&2; exit 1; fi
echo "ok"

step "Conformance suite against a local server"
dotnet run build/sample-library.cs -- "$WORK_DIR/books"
port="$(node -e 'const s=require("net").createServer().listen(0,()=>{console.log(s.address().port);s.close()})')"
admin_user="conformance"
admin_password="$(node -e 'console.log(require("crypto").randomBytes(24).toString("base64url"))')"
mkdir -p "$WORK_DIR/secrets"
printf '%s' "$admin_password" >"$WORK_DIR/secrets/Opdsy__Setup__AdminPassword"
ASPNETCORE_ENVIRONMENT=Production Opdsy__Port="$port" \
  Opdsy__ConfigDirectory="$WORK_DIR/config" Opdsy__SecretsDirectory="$WORK_DIR/secrets" \
  Opdsy__BooksDirectory="$WORK_DIR/books" Opdsy__Scanning__WatcherEnabled=false \
  Opdsy__Setup__AdminUser="$admin_user" Opdsy__Security__AllowInsecureLocalHttp=true \
  Opdsy__Libraries__0__Name=Fiction Opdsy__Libraries__0__Path=fiction \
  Opdsy__Libraries__1__Name=Non-fiction Opdsy__Libraries__1__Path=non-fiction \
  dotnet "$WORK_DIR/publish/Opdsy.Server.Host.dll" >"$WORK_DIR/server.log" 2>&1 &
SERVER_PID=$!
wait_for_library "$WORK_DIR/server.log"
OPDSY_CONFORMANCE_PASSWORD="$admin_password" dotnet run --project tests/Opdsy.Conformance --configuration Release --no-build -- \
  --url "http://127.0.0.1:$port" --user "$admin_user" --junit "$ARTIFACTS/conformance.junit.xml" \
  --require-media-types "$SAMPLE_MEDIA_TYPES" --atom-dump "$WORK_DIR/atom"
jar="$WORK_DIR/cookies.txt"
csrf="$(printf 'user = "%s:%s"\n' "$admin_user" "$admin_password" | curl -fs -K - -c "$jar" "http://127.0.0.1:$port/api/antiforgery" | node -e 'let s="";process.stdin.on("data",d=>s+=d).on("end",()=>console.log(JSON.parse(s).token))')"
backup_name="$(printf 'user = "%s:%s"\n' "$admin_user" "$admin_password" | curl -fs -K - -b "$jar" -X POST -H "X-CSRF-TOKEN: $csrf" "http://127.0.0.1:$port/api/admin/backups" | node -e 'let s="";process.stdin.on("data",d=>s+=d).on("end",()=>console.log(JSON.parse(s).name))')"
echo "Backup $backup_name created while the server was running."
kill "$SERVER_PID" 2>/dev/null || true
wait "$SERVER_PID" 2>/dev/null || true
SERVER_PID=""

step "Restore the backup into a fresh instance and rerun the conformance suite"
Opdsy__ConfigDirectory="$WORK_DIR/restored-config" Opdsy__Backup__Directory="$WORK_DIR/config/backups" \
  dotnet "$WORK_DIR/publish/Opdsy.Server.Host.dll" restore "$backup_name"
port="$(node -e 'const s=require("net").createServer().listen(0,()=>{console.log(s.address().port);s.close()})')"
ASPNETCORE_ENVIRONMENT=Production Opdsy__Port="$port" \
  Opdsy__ConfigDirectory="$WORK_DIR/restored-config" Opdsy__SecretsDirectory="$WORK_DIR/restored-secrets" \
  Opdsy__BooksDirectory="$WORK_DIR/books" Opdsy__Scanning__WatcherEnabled=false \
  Opdsy__Security__AllowInsecureLocalHttp=true \
  Opdsy__Libraries__0__Name=Fiction Opdsy__Libraries__0__Path=fiction \
  Opdsy__Libraries__1__Name=Non-fiction Opdsy__Libraries__1__Path=non-fiction \
  dotnet "$WORK_DIR/publish/Opdsy.Server.Host.dll" >"$WORK_DIR/server-restored.log" 2>&1 &
SERVER_PID=$!
wait_for_library "$WORK_DIR/server-restored.log"
curl -fs "http://127.0.0.1:$port/health/ready" >/dev/null || { echo "The restored instance is not ready." >&2; cat "$WORK_DIR/server-restored.log" >&2; exit 1; }
OPDSY_CONFORMANCE_PASSWORD="$admin_password" dotnet run --project tests/Opdsy.Conformance --configuration Release --no-build -- \
  --url "http://127.0.0.1:$port" --user "$admin_user" --junit "$ARTIFACTS/conformance-restored.junit.xml" \
  --require-media-types "$SAMPLE_MEDIA_TYPES"
kill "$SERVER_PID" 2>/dev/null || true
wait "$SERVER_PID" 2>/dev/null || true
SERVER_PID=""

step "OPDS 1.2 Atom against the RFC 4287 RELAX NG schema"
dotnet run build/atom-validate.cs -- "$WORK_DIR/atom" tools/cache

step "Server log contains no credentials"
basic_token="$(printf '%s:%s' "$admin_user" "$admin_password" | base64 | tr -d '\n')"
leaks="$({
  grep -nF -e "$admin_password" -e "$basic_token" "$WORK_DIR/server.log" "$WORK_DIR/server-restored.log"
  grep -niE 'authorization["'"'"']?[[:space:]]*[:=][[:space:]]*["'"'"']?[A-Za-z]+[[:space:]]+[^[:space:]]' "$WORK_DIR/server.log"
  grep -nE 'Basic[[:space:]]+[A-Za-z0-9+/]{8,}={0,2}' "$WORK_DIR/server.log"
} | cut -d: -f1 | sort -un | tr '\n' ' ' || true)"
if [[ -n "$leaks" ]]; then
  echo "The server log contains credentials or Authorization header values on lines: $leaks" >&2
  exit 1
fi
if ! grep -q "Created the first administrator" "$WORK_DIR/server.log" || ! grep -q "Audit " "$WORK_DIR/server.log"; then
  echo "The server log has no bootstrap or audit events, so the credential scan proved nothing." >&2
  exit 1
fi
echo "ok"

step "Admin UI end to end and accessibility"
dotnet publish src/Opdsy.Server.Host --configuration Release --no-restore \
  --output "$WORK_DIR/publish-e2e" -p:OpdsyBranding=opdsy -p:UseAppHost=false >/dev/null
OPDSY_E2E_PUBLISH="$WORK_DIR/publish-e2e" npm --prefix web/admin run e2e

step "Documentation lint"
npm run -s lint:docs
if command -v lychee >/dev/null; then
  lychee --offline --no-progress --exclude-path node_modules './**/*.md'
else
  echo "lychee not installed; skipping link check (brew install lychee)."
fi

printf '\n\033[1;32mAll checks passed.\033[0m\n'
