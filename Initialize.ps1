#Requires -RunAsAdministrator
$ErrorActionPreference = 'Stop'
$root = Join-Path $env:ProgramData 'InfraManager'
$pool = 'IIS AppPool\InfraManager'
$dll = Join-Path $PSScriptRoot 'site\Manager.dll'
if (!(Test-Path -LiteralPath $dll)) { throw 'Extract the full release archive first.' }
if (!(Test-Path -LiteralPath $root)) {
    New-Item -ItemType Directory -Path $root | Out-Null
    icacls $root /inheritance:r /grant:r '*S-1-5-18:(OI)(CI)F' '*S-1-5-32-544:(OI)(CI)F' "${pool}:(OI)(CI)RX"
    if ($LASTEXITCODE -ne 0) { throw 'Stop. Verify directory permissions.' }
    New-Item -ItemType Directory -Path "$root\keys" | Out-Null
    icacls "$root\keys" /grant:r "${pool}:(OI)(CI)M"
    if ($LASTEXITCODE -ne 0) { throw 'Stop. Verify key permissions.' }
} else {
    throw 'The configuration directory exists. Check its ACLs before manually resuming setup per README.'
}
dotnet $dll --init
if ($LASTEXITCODE -ne 0) { throw 'Setup failed. Check database, credentials and schema.' }
