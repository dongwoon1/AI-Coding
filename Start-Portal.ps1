param([switch]$NoBrowser, [switch]$CheckOnly,[switch]$Rebuild,[switch]$Demo)
$ErrorActionPreference='Stop'
Set-Location $PSScriptRoot
foreach ($tool in 'node.exe','npm.cmd','dotnet.exe') {
    if (!(Get-Command $tool -ErrorAction SilentlyContinue)) {throw "Missing $tool. Install Node.js and the .NET SDK first."}
}
$env:NG_CLI_ANALYTICS='false'
$env:DOTNET_CLI_TELEMETRY_OPTOUT='1'
$env:PGOPTIONS='-c client_min_messages=warning'
$env:ASPNETCORE_ENVIRONMENT='Production'
$env:ConnectionStrings__Portal=$null
$env:ConnectionStrings__Provision=$null
$contactFile = Join-Path $PSScriptRoot 'notice-contact.local.conf'
if (Test-Path -LiteralPath $contactFile) {
    $env:NoticeContact = (Get-Content -LiteralPath $contactFile -Raw -Encoding UTF8).Trim()
}
$env:PortalDemo = $Demo.IsPresent.ToString()
$folder = if ($Demo) {'AI-Coding-Demo'} else {'AI-Coding'}
$port = if ($Demo) {55433} else {55432}
$base = if ($Demo) {'http://127.0.0.1:5185'} else {'http://127.0.0.1:5184'}
$build = if ($Demo) {'Back/bin/Demo'} else {'Back/bin/Debug/net10.0'}
if ($CheckOnly) { $build='Back/bin/StartupCheck' }
if ($Demo) { Write-Host 'DEMO ONLY - fictional records. Use a separate password and do not enter personal information.' }
& "$PSScriptRoot\Database\setup.ps1" -Demo:$Demo
if (!$?) {throw 'Database setup failed'}
$env:PGPASSFILE=Join-Path $env:LOCALAPPDATA "$folder\pgpass.conf"
$admin=& "$env:ProgramFiles\PostgreSQL\17\bin\psql.exe" -X -w -h 127.0.0.1 -p $port -U portal_owner -d company_portal -At -c 'SELECT count(*) FROM credentials JOIN accounts USING(login) WHERE enabled AND is_admin'
if ($LASTEXITCODE -ne 0) {throw 'Cannot check administrator configuration'}
dotnet build Back --nologo -o $build
if ($LASTEXITCODE -ne 0) {throw 'Backend build failed'}
if ($admin -eq '0' -and !$CheckOnly) {
    Write-Host 'First run: set a local administrator password for admin01 (System Administrator).'
    & "$build/Portal.exe" provision admin01 SYSADMIN admin
    if ($LASTEXITCODE -ne 0) {throw 'Account setup failed'}
}
$env:PGPASSFILE=$null
Push-Location Front
try {
    if (!(Test-Path 'node_modules\.bin\ng.cmd') -or
        !(Test-Path 'node_modules\.package-lock.json') -or
        (Get-Item 'package-lock.json').LastWriteTimeUtc -gt (Get-Item 'node_modules\.package-lock.json' -Force).LastWriteTimeUtc) {
        npm.cmd ci --no-audit --no-fund
        if ($LASTEXITCODE -ne 0) {throw 'Install failed'}
    }
    # Reuse frontend output only when all inputs and published assets match the last local build.
    $output='dist\company-portal\browser'
    $stamp='dist\company-portal\local-build.txt'
    function Get-PortalFingerprint {
        $files=@(Get-ChildItem src,public -Recurse -File -Force)
        $files+=@(Get-Item angular.json,package.json,package-lock.json,tsconfig.json,tsconfig.app.json)
        if (Test-Path -LiteralPath $output) {$files+=@(Get-ChildItem $output -Recurse -File)}
        $parts=@(node.exe --version)
        $parts+=@($files | Sort-Object FullName | ForEach-Object {
            $_.FullName+':'+(Get-FileHash -LiteralPath $_.FullName -Algorithm SHA256).Hash
        })
        return ($parts -join '|')
    }
    $fingerprint=Get-PortalFingerprint
    if ($Rebuild -or !(Test-Path "$output\index.html") -or !(Test-Path $stamp) -or
        (Get-Content -LiteralPath $stamp -Raw -Encoding UTF8).Trim() -ne $fingerprint) {
        npm.cmd run build
        if ($LASTEXITCODE -ne 0) {throw 'Frontend build failed'}
        Set-Content -LiteralPath $stamp -Value (Get-PortalFingerprint) -Encoding UTF8
    } else {
        Write-Host 'Frontend already up to date.'
    }
} finally {Pop-Location}
$env:ASPNETCORE_WEBROOT=Join-Path $PSScriptRoot 'Front\dist\company-portal\browser'
$env:LaunchPortal=(!$NoBrowser -and !$CheckOnly).ToString()
if ($CheckOnly) {
    $base='http://127.0.0.1:15185'
    $server=Start-Process "$build/Portal.exe" -ArgumentList '--urls',$base -WindowStyle Hidden -PassThru
    try {
        for ($i=0; $i -lt 25; $i++) {
            if ($server.HasExited) {throw 'Check server stopped unexpectedly'}
            try {
                $menus=Invoke-RestMethod "$base/api/modules" -TimeoutSec 5
                break
            } catch {Start-Sleep -Milliseconds 500}
        }
        if ($menus.Count -lt 8) {throw 'Database failed'}
        $index=Invoke-WebRequest -UseBasicParsing "$base/orders"
        if ($index.Content -notmatch '<app-root') {throw 'Frontend missing'}
        Write-Host "Portal ready. Active administrators: $admin"
    } finally {
        if (!$server.HasExited) {$server.Kill();$server.WaitForExit()}
    }
    return
}
Write-Host "Company Portal - $base - Stop with Ctrl+C"
& "$build/Portal.exe" --urls $base
if ($LASTEXITCODE -ne 0) {throw 'Portal stopped unexpectedly'}
