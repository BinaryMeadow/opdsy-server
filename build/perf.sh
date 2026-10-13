#!/usr/bin/env bash
set -euo pipefail
cd "$(dirname "$0")/.."

BOOKS=50000
VUS=8
DURATION=60s
WARMUP=10s
SETTLE=120
WORK=""
KEEP_LIBRARY=false
PUBLISH=""
SCENARIOS=all
SCAN_ONLY=false

while [[ $# -gt 0 ]]; do
  case "$1" in
    --books) BOOKS="$2"; shift 2 ;;
    --vus) VUS="$2"; shift 2 ;;
    --duration) DURATION="$2"; shift 2 ;;
    --warmup) WARMUP="$2"; shift 2 ;;
    --settle) SETTLE="$2"; shift 2 ;;
    --work) WORK="$2"; shift 2 ;;
    --publish) PUBLISH="$2"; shift 2 ;;
    --scenarios) SCENARIOS="$2"; shift 2 ;;
    --keep-library) KEEP_LIBRARY=true; shift ;;
    --scan-only) SCAN_ONLY=true; shift ;;
    *) echo "Unknown option $1" >&2; exit 2 ;;
  esac
done

if (( BOOKS < 74 )); then echo "--books must be at least 74." >&2; exit 2; fi
WORK="$(mkdir -p "${WORK:-artifacts/perf/work}" && cd "${WORK:-artifacts/perf/work}" && pwd)"
RESULTS="$PWD/artifacts/perf/results-$(date -u +%Y%m%dT%H%M%SZ)"
mkdir -p "$WORK" "$RESULTS"
SERVER_PID=""

cleanup() {
  if [[ -n "$SERVER_PID" ]]; then kill "$SERVER_PID" 2>/dev/null || true; wait "$SERVER_PID" 2>/dev/null || true; fi
  rm -rf "$WORK/config" "$WORK/secrets"
  if [[ "$KEEP_LIBRARY" != true ]]; then rm -rf "$WORK/books"; fi
}
trap cleanup EXIT

rss_mb() { echo $(( $(ps -o rss= -p "$SERVER_PID" | tr -d ' ') / 1024 )); }

settled_rss() {
  local lowest=999999 now
  for _ in $(seq 1 $(( $1 / 10 ))); do
    sleep 10
    now="$(rss_mb)"
    if (( now < lowest )); then lowest="$now"; fi
  done
  echo "$lowest"
}

if [[ -n "$PUBLISH" ]]; then PUBLISH="$(cd "$PUBLISH" && pwd)"; fi
if [[ -z "$PUBLISH" ]]; then
  PUBLISH="$WORK/publish"
  dotnet publish src/Opdsy.Server.Host --configuration Release --output "$PUBLISH" -p:UseAppHost=false >/dev/null
fi

if [[ ! -d "$WORK/books/bulk" ]]; then
  echo "Generating $BOOKS publications in $WORK/books"
  generate_start=$(date +%s)
  dotnet run build/sample-library.cs -- "$WORK/books" --bulk $(( BOOKS - 73 ))
  echo "Generated in $(( $(date +%s) - generate_start )) s, $(du -sh "$WORK/books" | cut -f1)"
fi

dotnet build build/load-test.cs >/dev/null
port="$(node -e 'const s=require("net").createServer().listen(0,()=>{console.log(s.address().port);s.close()})')"
user="perf"
password="$(node -e 'console.log(require("crypto").randomBytes(24).toString("base64url"))')"
rm -rf "$WORK/config" "$WORK/secrets"
mkdir -p "$WORK/secrets"
printf '%s' "$password" >"$WORK/secrets/Opdsy__Setup__AdminPassword"

ASPNETCORE_ENVIRONMENT=Production Opdsy__Port="$port" \
  Opdsy__ConfigDirectory="$WORK/config" Opdsy__SecretsDirectory="$WORK/secrets" \
  Opdsy__BooksDirectory="$WORK/books" Opdsy__Scanning__WatcherEnabled=false \
  Opdsy__Setup__AdminUser="$user" Opdsy__Security__AllowInsecureLocalHttp=true \
  Opdsy__Security__SearchPermitsPerMinute=100000 Opdsy__Security__PagePermitsPerMinute=100000 \
  Opdsy__Libraries__0__Name=Fiction Opdsy__Libraries__0__Path=fiction \
  Opdsy__Libraries__1__Name=Non-fiction Opdsy__Libraries__1__Path=non-fiction \
  Opdsy__Libraries__2__Name=Bulk Opdsy__Libraries__2__Path=bulk \
  Opdsy__Libraries__3__Name=Comics Opdsy__Libraries__3__Path=comics \
  ASPNETCORE_CONTENTROOT="$PUBLISH" dotnet "$PUBLISH/Opdsy.Server.Host.dll" >"$RESULTS/server.log" 2>&1 &
SERVER_PID=$!

export OPDSY_LOAD_PASSWORD="$password"
base="http://127.0.0.1:$port"
for _ in $(seq 1 120); do curl -fs "$base/health/live" >/dev/null 2>&1 && break; sleep 0.5; done
kill -0 "$SERVER_PID" 2>/dev/null || { cat "$RESULTS/server.log" >&2; exit 1; }
echo "Server started (PID $SERVER_PID, RSS $(rss_mb) MB)"

dotnet run build/load-test.cs --no-build -- --url "$base" --user "$user" --wait-for "$BOOKS" --duration 0 | tee "$RESULTS/scan.txt"
echo "RSS right after the scan: $(rss_mb) MB" | tee -a "$RESULTS/memory.txt"
echo "Idle RSS after the scan (lowest over ${SETTLE} s): $(settled_rss "$SETTLE") MB" | tee -a "$RESULTS/memory.txt"
if [[ "$SCAN_ONLY" == true ]]; then echo "Results in $RESULTS"; exit 0; fi

dotnet run build/load-test.cs --no-build -- --url "$base" --user "$user" --vus "$VUS" --duration "$DURATION" --warmup "$WARMUP" \
  --scenarios "$SCENARIOS" --json "$RESULTS/mixed.json" | tee "$RESULTS/mixed.txt"
echo "Peak-ish RSS right after the load: $(rss_mb) MB" | tee -a "$RESULTS/memory.txt"

for scenario in browse search; do
  dotnet run build/load-test.cs --no-build -- --url "$base" --user "$user" --vus "$VUS" --duration "$DURATION" --warmup "$WARMUP" \
    --scenarios "$scenario" --json "$RESULTS/$scenario.json" | tee "$RESULTS/$scenario.txt"
done

echo "Idle RSS after the load (lowest over ${SETTLE} s): $(settled_rss "$SETTLE") MB" | tee -a "$RESULTS/memory.txt"
grep -E "Scan [0-9a-f-]+ of library .* (started|completed)" "$RESULTS/server.log" >"$RESULTS/scan-log.txt" || true
du -sh "$WORK/config" | tee -a "$RESULTS/memory.txt"
echo "Results in $RESULTS"
