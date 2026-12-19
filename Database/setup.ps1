param([switch]$Demo)
$port = if ($Demo) {55433} else {55432}
$folder = if ($Demo) {'AI-Coding-Demo'} else {'AI-Coding'}
$ErrorActionPreference = 'Stop'
$bin = Join-Path $env:ProgramFiles 'PostgreSQL\17\bin'
$root = Join-Path $env:LOCALAPPDATA $folder
$data = Join-Path $root 'pgdata'
$env:PGPASSFILE = Join-Path $root 'pgpass.conf'
$env:PGCLIENTENCODING = 'UTF8'
$env:PGPASSWORD = $null
$env:PGSERVICE = $null
$env:PGOPTIONS = '-c client_min_messages=warning'
function Invoke-PgTool($tool, [string[]]$params) {
    & (Join-Path $bin "$tool.exe") @params
    if ($LASTEXITCODE -ne 0) { throw "$tool failed: $LASTEXITCODE" }
}
if (!(Test-Path "$bin\initdb.exe")) { throw 'Install PostgreSQL 17 first.' }
if (!(Test-Path $root)) {
    New-Item -ItemType Directory $root | Out-Null
}
if ((Get-Item -LiteralPath $root).Attributes -band [IO.FileAttributes]::ReparsePoint) {
    throw 'Database root cannot be a symbolic link or junction.'
}
$sid = [System.Security.Principal.WindowsIdentity]::GetCurrent().User.Value
icacls.exe $root /inheritance:r /grant:r "*$($sid):(OI)(CI)F" | Out-Null
if ($LASTEXITCODE -ne 0) { throw 'Cannot secure database directory.' }
if (!(Test-Path "$data\PG_VERSION")) {
    if ((Test-Path $data) -or (Test-Path $env:PGPASSFILE)) { throw 'Incomplete setup. Check local data folder.' }
    $bytes = New-Object byte[] 32
    [Security.Cryptography.RandomNumberGenerator]::Create().GetBytes($bytes)
    $pw = [Convert]::ToBase64String($bytes)
    $tmp = Join-Path $root 'init.pw'
    try {
        Set-Content $tmp $pw -Encoding Ascii
        Invoke-PgTool initdb @('-D',$data,'-U','portal_owner','-A','scram-sha-256',"--pwfile=$tmp",'-E','UTF8','--locale=C')
        Set-Content $env:PGPASSFILE "127.0.0.1:$($port):*:portal_owner:$pw" -Encoding Ascii
    } finally { Remove-Item -LiteralPath $tmp -ErrorAction SilentlyContinue }
}
if (!(Test-Path $env:PGPASSFILE)) { throw 'Missing local credentials.' }
& "$bin\pg_ctl.exe" status -D $data | Out-Null
if ($LASTEXITCODE -ne 0) {
    # Start the server in its own console so it cannot keep the caller's output pipe open.
    $arguments = 'start -D "{0}" -l "{1}" -o "-h 127.0.0.1 -p {2}" -w -t 60' -f $data, "$root\postgres.log", $port
    $controller = Start-Process -FilePath "$bin\pg_ctl.exe" -ArgumentList $arguments -WindowStyle Hidden -PassThru
    if (!$controller.WaitForExit(70000) -or $controller.ExitCode -ne 0) {
        throw "PostgreSQL could not start. Check $root\postgres.log"
    }
}
$conn = @('-X','-w','-h','127.0.0.1','-p',"$port",'-U','portal_owner','-v','ON_ERROR_STOP=1')
$actual = & "$bin\psql.exe" @conn -d postgres -At -c 'SHOW data_directory'
if ($LASTEXITCODE -ne 0 -or [IO.Path]::GetFullPath("$actual") -ne [IO.Path]::GetFullPath($data)) {
    throw 'Unexpected PostgreSQL instance. Setup stopped.'
}
Invoke-PgTool psql ($conn + @('-d','postgres','-f',"$PSScriptRoot\create.sql"))
Invoke-PgTool psql ($conn + @('-d','company_portal','-1','-f',"$PSScriptRoot\schema.sql",'-f',"$PSScriptRoot\seed.sql"))

# Keep the runtime credential separate from the bootstrap credential.
$runtime = Join-Path $root 'runtime.conf'
if (!(Test-Path $runtime)) {
    $random = New-Object byte[] 32
    [Security.Cryptography.RandomNumberGenerator]::Create().GetBytes($random)
    $secret = [Convert]::ToBase64String($random)
    Set-Content $runtime "127.0.0.1:$($port):company_portal:portal_app:$secret" -Encoding Ascii
}
$env:PORTAL_DB_KEY = (Get-Content $runtime -Raw).Trim().Split(':')[-1]
try {
    Invoke-PgTool psql ($conn + @('-d','company_portal','-1','-f',"$PSScriptRoot\role.sql",'-f',"$PSScriptRoot\runtime.sql"))
} finally { $env:PORTAL_DB_KEY = $null }

Invoke-PgTool psql ($conn + @('-d','company_portal','-1','-f',"$PSScriptRoot\workforce.sql",'-f',"$PSScriptRoot\payroll-samples.sql"))
