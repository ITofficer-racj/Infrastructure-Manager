#Requires -RunAsAdministrator
[CmdletBinding()]
param(
    [string]$Archive,
    [switch]$Restore,
    [string]$ManagerDll = 'C:\InfraManager-Backups\worker\Manager.dll'
)
$ErrorActionPreference = 'Stop'
$dotnet = Join-Path $env:ProgramFiles 'dotnet\dotnet.exe'
if (!(Test-Path -LiteralPath $ManagerDll -PathType Leaf)) {
    throw 'Missing recovery tool. Prepare a clean host using Install-Backup.ps1 -RecoveryOnly from the complete release.'
}
if (!$Archive) { $Archive = (Read-Host 'Full local path to the .imgr file').Trim('"') }
$file = Get-Item -LiteralPath $Archive
if ($file.PSIsContainer -or $file.Extension -ne '.imgr' -or $file.FullName.StartsWith('\\')) { throw 'Select a local .imgr file.' }
if (!$Restore) {
    & $dotnet $ManagerDll --imgr-verify $file.FullName
    if ($LASTEXITCODE -ne 0) { throw 'Verification failed. No database changes.' }
    Write-Host 'Verification only. Nothing was restored.'
    return
}
Import-Module WebAdministration
$name = 'InfraManager'
if ((Get-Website -Name $name).State -ne 'Stopped' -or (Get-WebAppPoolState -Name $name).Value -ne 'Stopped') {
    throw 'Recovery requires the dedicated site and pool to be stopped on the isolated target.'
}
$job = Get-ScheduledTask -TaskName 'InfraManager Backup' -ErrorAction SilentlyContinue
if ($job -and $job.State -ne 'Disabled') { throw 'Disable the scheduled backup on the isolated target before recovery.' }
Write-Host 'OFFLINE recovery only. All seven target tables must be empty. Never empty production tables.'
Write-Host "Source: $($file.FullName)"
& $dotnet $ManagerDll --imgr-restore $file.FullName
if ($LASTEXITCODE -ne 0) { throw 'Restore did not complete. Leave the target stopped and check RECOVERY.md.' }
Write-Host 'Recovery finished. Validate on the isolated host before putting it in service.'
