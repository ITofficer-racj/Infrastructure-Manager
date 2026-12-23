#Requires -RunAsAdministrator
param([switch]$RecoveryOnly)
$ErrorActionPreference = 'Stop'
$vault = 'C:\InfraManager-Backups'
$cfg = Join-Path $env:ProgramData 'InfraManager'
$dotnet = Join-Path $env:ProgramFiles 'dotnet\dotnet.exe'
$name = 'InfraManager Backup'
$pool = 'IIS AppPool\InfraManager'
function New-ProtectedFolder([string]$Path,[string]$PoolAccess) {
    if (Test-Path -LiteralPath $Path) { throw "Folder already exists. Check permissions before proceeding: $Path" }
    New-Item -ItemType Directory -Path $Path | Out-Null
    $rights = @('*S-1-5-18:(OI)(CI)F','*S-1-5-32-544:(OI)(CI)F')
    if ($PoolAccess) { $rights += "${pool}:(OI)(CI)$PoolAccess" }
    & icacls.exe $Path /inheritance:r /grant:r @rights
    if ($LASTEXITCODE -ne 0) { throw "ACL failed: $Path" }
}
if (!(Test-Path "$PSScriptRoot\site\Manager.dll") -or !(Test-Path $dotnet)) { throw 'Extract complete release and check .NET installation.' }
if ($RecoveryOnly) {
    if (Test-Path $cfg) { throw 'RecoveryOnly is for a clean host without existing configuration.' }
    New-ProtectedFolder $cfg 'RX'
    New-ProtectedFolder "$cfg\keys" 'M'
} elseif (!(Test-Path "$cfg\database.bin") -or !(Test-Path "$cfg\keys\key-*.xml")) { throw 'Existing manager database and keys required.' }
function Assert-Private([string]$Folder) {
    $acl = Get-Acl -LiteralPath $Folder
    $trusted = @('S-1-5-18','S-1-5-32-544',[System.Security.Principal.WindowsIdentity]::GetCurrent().User.Value)
    if ($acl.GetOwner([System.Security.Principal.SecurityIdentifier]).Value -notin $trusted -or (Get-Item -LiteralPath $Folder -Force).Attributes.HasFlag([IO.FileAttributes]::ReparsePoint)) { throw "Unexpected owner or link: $Folder" }
    foreach ($entry in $acl.GetAccessRules($true,$true,[System.Security.Principal.SecurityIdentifier])) {
        if ($entry.AccessControlType -eq 'Allow' -and $entry.IdentityReference.Value -notin $trusted) { throw "Unexpected access to $Folder" }
    }
}
if (!(Test-Path $vault)) { New-ProtectedFolder $vault '' }
elseif (!(Test-Path "$vault\worker\Manager.dll") -or (Get-Item $vault).Attributes.HasFlag([IO.FileAttributes]::ReparsePoint)) { throw 'Unknown vault. Inspect before setup.' }
Assert-Private $vault
if (!(Test-Path "$cfg\backup-status")) { New-ProtectedFolder "$cfg\backup-status" 'RX' }
$worker = "$vault\worker"
if (!(Test-Path $worker)) {
    New-Item -ItemType Directory -Path $worker | Out-Null
    foreach ($item in @('Manager.dll','Manager.runtimeconfig.json','Manager.deps.json','MySqlConnector.dll','System.Security.Cryptography.ProtectedData.dll')) {
        Copy-Item -LiteralPath "$PSScriptRoot\site\$item" -Destination $worker
    }
}
Assert-Private $worker
foreach ($file in Get-ChildItem -LiteralPath $worker -Force) { Assert-Private $file.FullName }
$dll = "$worker\Manager.dll"
if (!(Test-Path "$vault\BeforeRestore")) { New-ProtectedFolder "$vault\BeforeRestore" "M" }
if ($RecoveryOnly) { Write-Host 'Clean recovery folders ready. Follow RECOVERY.md.'; return }
if (!(Test-Path "$vault\recovery.bin")) {
    Write-Host 'Save a unique recovery password (20+ characters) OFF the server. Input is hidden.'
    & $dotnet $dll --imgr-setup
    if ($LASTEXITCODE -ne 0) { throw 'Recovery password setup failed.' }
}
& $dotnet $dll --imgr-now
if ($LASTEXITCODE -ne 0) { throw 'First backup failed. No new task registered.' }
$latest = Get-ChildItem $vault -Filter '*.imgr' -File | Sort-Object LastWriteTimeUtc -Descending | Select-Object -First 1
Write-Host 'Enter your recovery password again to verify the saved archive.'
& $dotnet $dll --imgr-verify $latest.FullName
if ($LASTEXITCODE -ne 0) { throw 'Verification failed. Check password and retry.' }
$action = New-ScheduledTaskAction -Execute $dotnet -Argument ('"' + $dll + '" --imgr-tick') -WorkingDirectory $worker
$trigger = New-ScheduledTaskTrigger -Once -At (Get-Date).AddMinutes(1) -RepetitionInterval (New-TimeSpan -Minutes 1)
$settings = New-ScheduledTaskSettingsSet -StartWhenAvailable -MultipleInstances IgnoreNew -ExecutionTimeLimit (New-TimeSpan -Hours 2)
Register-ScheduledTask -TaskName $name -Action $action -Trigger $trigger -Settings $settings -User 'SYSTEM' -RunLevel Highest -Force | Out-Null
Start-ScheduledTask -TaskName $name
Start-Sleep -Seconds 5
$info = Get-ScheduledTaskInfo -TaskName $name
if ($info.LastTaskResult -ne 0) { throw "Check scheduled task result: $($info.LastTaskResult)" }
Write-Host 'Backup verified and worker installed. Check /backups after deployment.'
