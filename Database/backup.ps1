[CmdletBinding()]
param(
    [ValidateSet('Backup','Verify','RestoreCopy')][string]$Action='Backup',
    [string]$Archive
)
$ErrorActionPreference='Stop'
$root=Join-Path $env:LOCALAPPDATA 'AI-Coding'
$folder=Join-Path $root 'backups'
$bin=Join-Path $env:ProgramFiles 'PostgreSQL\17\bin'
$env:PGPASSFILE=Join-Path $root 'pgpass.conf'
$env:PGPASSWORD=$null
$env:PGCLIENTENCODING='UTF8'
$env:PGOPTIONS=$null
if (!(Test-Path -LiteralPath $env:PGPASSFILE)) {throw 'Run Setup-Database.cmd first.'}
$connection=@('-w','-h','127.0.0.1','-p','55432','-U','portal_owner')
function Invoke-LocalPg([string]$Tool,[string[]]$Parameters) {
    & (Join-Path $bin "$Tool.exe") @Parameters
    if ($LASTEXITCODE -ne 0) {throw "$Tool failed ($LASTEXITCODE)"}
}
function Confirm-Archive([string]$File) {
    $expected=(Get-Content -LiteralPath "$File.sha256" -Raw).Trim()
    $actual=(Get-FileHash -LiteralPath $File -Algorithm SHA256).Hash
    if ($expected -ne $actual) {throw 'SHA-256 verification failed.'}
    $list=Invoke-LocalPg pg_restore @('--list',$File)
    foreach ($table in 'accounts','items','orders','employees','attendance','inventory') {
        if (!($list -match " TABLE DATA public $table ")) {throw "Missing table: $table"}
    }
    Write-Host "Archive verified: $File"
}
if ($Action -eq 'Backup') {
    if (!(Test-Path -LiteralPath $folder)) {New-Item -ItemType Directory -Path $folder | Out-Null}
    $name='company_portal_'+(Get-Date -Format 'yyyyMMdd_HHmmss_fff')+'.dump'
    $file=Join-Path $folder $name
    if (Test-Path -LiteralPath $file) {throw 'Archive name already in use.'}
    Invoke-LocalPg pg_dump ($connection+@('-Fc','--no-owner','--no-privileges','-d','company_portal','-f',"$file.partial"))
    Rename-Item -LiteralPath "$file.partial" -NewName $name
    (Get-FileHash -LiteralPath $file -Algorithm SHA256).Hash | Set-Content -LiteralPath "$file.sha256" -Encoding Ascii
    Confirm-Archive $file
    return
}
if ($Archive -notmatch '^company_portal_[0-9]{8}_[0-9]{6}_[0-9]{3}\.dump$') {
    throw 'Specify the archive file name from the local backups directory.'
}
$file=Join-Path $folder $Archive
Confirm-Archive $file
if ($Action -eq 'Verify') {return}

# Only restore into a newly created database. Never replace an existing database.
$copy='portal_restore_'+(Get-Date -Format 'yyyyMMdd_HHmmss_fff')
Invoke-LocalPg createdb ($connection+@('--template=template0',$copy))
Write-Host "Created isolated restore database: $copy"
Invoke-LocalPg pg_restore ($connection+@('--single-transaction','--no-owner','--no-privileges','--exit-on-error','-d',$copy,$file))
Invoke-LocalPg psql ($connection+@('-X','-d',$copy,'-v','ON_ERROR_STOP=1','-c',"SELECT (SELECT count(*) FROM modules) AS modules,(SELECT count(*) FROM employees) AS employees,(SELECT count(*) FROM orders) AS orders,(SELECT count(*) FROM stock_movements) AS movements;"))
Write-Host "Restored into $copy. The application still uses company_portal."
