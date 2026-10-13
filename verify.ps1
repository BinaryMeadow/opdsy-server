#!/usr/bin/env pwsh
$ErrorActionPreference = 'Stop'
$PSNativeCommandUseErrorActionPreference = $true
Set-Location $PSScriptRoot

$env:OPDSY_LOCKED_RESTORE = 'true'
$env:DOTNET_CLI_TELEMETRY_OPTOUT = '1'
$artifacts = 'artifacts'
$work = Join-Path $PSScriptRoot "$artifacts/verify-work"
Remove-Item -Recurse -Force $work -ErrorAction SilentlyContinue
New-Item -ItemType Directory -Path $work | Out-Null
$server = $null

function Step([string] $name) { Write-Host "`n==> $name" -ForegroundColor White }

try {
    Step 'Restore (locked)'
    dotnet tool restore | Out-Null
    dotnet restore Opdsy.Server.slnx --locked-mode
    if (-not (Test-Path node_modules)) { npm ci --ignore-scripts }
    $nodeVersion = [Version](node -p 'process.versions.node')
    if ($nodeVersion -lt [Version]'22.12.0') { throw 'Node.js 22.12 or later is required for the admin interface.' }
    npm --prefix web/admin ci --ignore-scripts
    npm --prefix web/admin exec -- playwright install chromium

    Step 'Admin UI lint, unit tests and build'
    npm --prefix web/admin run lint
    npm --prefix web/admin test
    npm --prefix web/admin run build

    Step 'Formatting'
    dotnet format Opdsy.Server.slnx --verify-no-changes --no-restore

    Step 'Build with analysers'
    dotnet build Opdsy.Server.slnx --configuration Release --no-restore

    Step 'Model and migrations in sync'
    dotnet ef migrations has-pending-model-changes --project src/Opdsy.Server.Data `
        --startup-project src/Opdsy.Server.Host --configuration Release --no-build

    Step 'Fixture register'
    dotnet run build/fixture-register.cs -- tests/fixtures

    Step 'Third-party notices are up to date'
    dotnet run build/third-party-notices.cs -- --check

    Step 'Tests with coverage'
    Remove-Item -Recurse -Force "$artifacts/test-results" -ErrorAction SilentlyContinue
    dotnet test --solution Opdsy.Server.slnx --configuration Release --no-build `
        --results-directory "$artifacts/test-results" `
        -- --coverlet --coverlet-output-format cobertura --coverlet-exclude-by-file '**/Migrations/*.cs'
    dotnet run build/coverage-gate.cs -- "$artifacts/test-results"

    Step 'Branding: placeholder build contains no OPDSy assets'
    $publish = Join-Path $work 'publish'
    dotnet publish src/Opdsy.Server.Host --configuration Release --no-restore `
        --output $publish -p:OpdsyBranding=placeholder -p:UseAppHost=false | Out-Null
    $brand = Get-ChildItem branding/opdsy -File | Get-FileHash -Algorithm SHA256 | ForEach-Object Hash
    $leaks = Get-ChildItem $publish -Recurse -File | Get-FileHash -Algorithm SHA256 | Where-Object { $brand -contains $_.Hash }
    if ($leaks) { throw "OPDSy brand assets found in a placeholder build: $($leaks.Path -join ', ')" }
    Write-Host 'ok'

    Step 'Conformance suite against a local server'
    $sampleBooks = 73
    $sampleMediaTypes = 'application/epub+zip,application/pdf,application/vnd.amazon.ebook,application/x-mobipocket-ebook,application/x-fictionbook+xml,text/markdown,text/plain,application/vnd.comicbook+zip,application/vnd.comicbook-rar,application/x-cb7,application/x-cbt,audio/mpeg,audio/mp4'
    $books = Join-Path $work 'books'
    dotnet run build/sample-library.cs -- $books
    $listener = [Net.Sockets.TcpListener]::new([Net.IPAddress]::Loopback, 0)
    $listener.Start(); $port = $listener.LocalEndpoint.Port; $listener.Stop()
    $adminUser = 'conformance'
    $passwordBytes = [byte[]]::new(24)
    [System.Security.Cryptography.RandomNumberGenerator]::Fill($passwordBytes)
    $adminPassword = [Convert]::ToBase64String($passwordBytes).TrimEnd('=').Replace('+', '-').Replace('/', '_')
    $secrets = Join-Path $work 'secrets'
    New-Item -ItemType Directory -Force $secrets | Out-Null
    [System.IO.File]::WriteAllText((Join-Path $secrets 'Opdsy__Setup__AdminPassword'), $adminPassword)
    $basicToken = [Convert]::ToBase64String([System.Text.Encoding]::UTF8.GetBytes("$($adminUser):$adminPassword"))
    $authHeaders = @{ Authorization = "Basic $basicToken" }
    $serverEnv = @{
        ASPNETCORE_ENVIRONMENT = 'Production'
        Opdsy__Port = "$port"
        Opdsy__ConfigDirectory = Join-Path $work 'config'
        Opdsy__SecretsDirectory = $secrets
        Opdsy__BooksDirectory = $books
        Opdsy__Scanning__WatcherEnabled = 'false'
        Opdsy__Setup__AdminUser = $adminUser
        Opdsy__Security__AllowInsecureLocalHttp = 'true'
        Opdsy__Libraries__0__Name = 'Fiction'
        Opdsy__Libraries__0__Path = 'fiction'
        Opdsy__Libraries__1__Name = 'Non-fiction'
        Opdsy__Libraries__1__Path = 'non-fiction'
    }
    foreach ($entry in $serverEnv.GetEnumerator()) { Set-Item "Env:$($entry.Key)" $entry.Value }
    $server = Start-Process dotnet -ArgumentList (Join-Path $publish 'Opdsy.Server.Host.dll') -PassThru `
        -RedirectStandardOutput (Join-Path $work 'server.log') -RedirectStandardError (Join-Path $work 'server.err')
    $scanned = 0
    foreach ($i in 1..120) {
        try {
            $libraries = Invoke-RestMethod "http://127.0.0.1:$port/opds/v2/folders" -Headers $authHeaders
            $scanned = ($libraries.navigation | ForEach-Object { $_.properties.numberOfItems } | Measure-Object -Sum).Sum
            if ($scanned -eq $sampleBooks) { break }
        }
        catch { if ($server.HasExited) { break } }
        Start-Sleep -Milliseconds 500
    }
    if ($scanned -ne $sampleBooks) { Get-Content (Join-Path $work 'server.log'); throw "The sample library was not scanned in time ($scanned of $sampleBooks)." }
    $env:OPDSY_CONFORMANCE_PASSWORD = $adminPassword
    try {
        dotnet run --project tests/Opdsy.Conformance --configuration Release --no-build -- `
            --url "http://127.0.0.1:$port" --user $adminUser --junit "$artifacts/conformance.junit.xml" `
            --require-media-types $sampleMediaTypes --atom-dump (Join-Path $work 'atom')
    }
    finally { Remove-Item Env:OPDSY_CONFORMANCE_PASSWORD -ErrorAction SilentlyContinue }
    $session = $null
    $csrf = (Invoke-RestMethod "http://127.0.0.1:$port/api/antiforgery" -Headers $authHeaders -SessionVariable session).token
    $backup = Invoke-RestMethod "http://127.0.0.1:$port/api/admin/backups" -Method Post -Headers ($authHeaders + @{ 'X-CSRF-TOKEN' = $csrf }) -WebSession $session
    Write-Host "Backup $($backup.name) created while the server was running."
    Stop-Process -Id $server.Id -Force
    $server.WaitForExit()

    Step 'Restore the backup into a fresh instance and rerun the conformance suite'
    $restoredConfig = Join-Path $work 'restored-config'
    $env:Opdsy__ConfigDirectory = $restoredConfig
    $env:Opdsy__Backup__Directory = Join-Path $work 'config/backups'
    dotnet (Join-Path $publish 'Opdsy.Server.Host.dll') restore $backup.name
    Remove-Item Env:Opdsy__Backup__Directory -ErrorAction SilentlyContinue
    Remove-Item Env:Opdsy__Setup__AdminUser -ErrorAction SilentlyContinue
    $listener = [Net.Sockets.TcpListener]::new([Net.IPAddress]::Loopback, 0)
    $listener.Start(); $port = $listener.LocalEndpoint.Port; $listener.Stop()
    $env:Opdsy__Port = "$port"
    $env:Opdsy__SecretsDirectory = Join-Path $work 'restored-secrets'
    $server = Start-Process dotnet -ArgumentList (Join-Path $publish 'Opdsy.Server.Host.dll') -PassThru `
        -RedirectStandardOutput (Join-Path $work 'server-restored.log') -RedirectStandardError (Join-Path $work 'server-restored.err')
    $scanned = 0
    foreach ($i in 1..120) {
        try {
            $libraries = Invoke-RestMethod "http://127.0.0.1:$port/opds/v2/folders" -Headers $authHeaders
            $scanned = ($libraries.navigation | ForEach-Object { $_.properties.numberOfItems } | Measure-Object -Sum).Sum
            if ($scanned -eq $sampleBooks) { break }
        }
        catch { if ($server.HasExited) { break } }
        Start-Sleep -Milliseconds 500
    }
    if ($scanned -ne $sampleBooks) { Get-Content (Join-Path $work 'server-restored.log'); throw "The restored instance did not serve the library ($scanned of $sampleBooks)." }
    Invoke-RestMethod "http://127.0.0.1:$port/health/ready" | Out-Null
    $env:OPDSY_CONFORMANCE_PASSWORD = $adminPassword
    try {
        dotnet run --project tests/Opdsy.Conformance --configuration Release --no-build -- `
            --url "http://127.0.0.1:$port" --user $adminUser --junit "$artifacts/conformance-restored.junit.xml" `
            --require-media-types $sampleMediaTypes
    }
    finally { Remove-Item Env:OPDSY_CONFORMANCE_PASSWORD -ErrorAction SilentlyContinue }
    Stop-Process -Id $server.Id -Force
    $server.WaitForExit()
    foreach ($key in $serverEnv.Keys) { Remove-Item "Env:$key" -ErrorAction SilentlyContinue }

    Step 'OPDS 1.2 Atom against the RFC 4287 RELAX NG schema'
    dotnet run build/atom-validate.cs -- (Join-Path $work 'atom') tools/cache

    Step 'Server log contains no credentials'
    $log = (Get-Content -Raw (Join-Path $work 'server.log')) + (Get-Content -Raw (Join-Path $work 'server.err') -ErrorAction SilentlyContinue) + (Get-Content -Raw (Join-Path $work 'server-restored.log') -ErrorAction SilentlyContinue)
    if ($log.Contains($adminPassword) -or $log.Contains($basicToken) -or
        $log -match '(?i)authorization["'']?\s*[:=]\s*["'']?[A-Za-z]+\s+\S' -or
        $log -cmatch 'Basic\s+[A-Za-z0-9+/]{8,}={0,2}') {
        throw 'The server log contains credentials or Authorization header values.'
    }
    if (-not $log.Contains('Created the first administrator') -or -not $log.Contains('Audit ')) {
        throw 'The server log has no bootstrap or audit events, so the credential scan proved nothing.'
    }
    Write-Host 'ok'

    Step 'Admin UI end to end and accessibility'
    $publishE2e = Join-Path $work 'publish-e2e'
    dotnet publish src/Opdsy.Server.Host --configuration Release --no-restore `
        --output $publishE2e -p:OpdsyBranding=opdsy -p:UseAppHost=false | Out-Null
    $env:OPDSY_E2E_PUBLISH = $publishE2e
    try { npm --prefix web/admin run e2e }
    finally { Remove-Item Env:OPDSY_E2E_PUBLISH -ErrorAction SilentlyContinue }

    Step 'Documentation lint'
    npm run -s lint:docs
    if (Get-Command lychee -ErrorAction SilentlyContinue) {
        lychee --offline --no-progress --exclude-path node_modules './**/*.md'
    }
    else {
        Write-Host 'lychee not installed; skipping link check.'
    }

    Write-Host "`nAll checks passed." -ForegroundColor Green
}
finally {
    if ($server -and -not $server.HasExited) { Stop-Process -Id $server.Id -Force }
    if ($serverEnv) { foreach ($key in $serverEnv.Keys) { Remove-Item "Env:$key" -ErrorAction SilentlyContinue } }
    Remove-Item -Recurse -Force $work -ErrorAction SilentlyContinue
}
