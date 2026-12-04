# Uninstalls SeeClaudeCode: removes its Claude Code hooks, the logon shortcut and the program folder.
# Run: powershell -ExecutionPolicy Bypass -File uninstall.ps1
$ErrorActionPreference = 'Stop'

$dest = Join-Path $env:USERPROFILE '.claude\SeeClaudeCode'
$exe = Join-Path $dest 'SeeClaudeCode.exe'
$startup = [Environment]::GetFolderPath('Startup')
$shortcuts = @((Join-Path $startup 'SeeClaudeCode.lnk'), (Join-Path $startup 'ClaudeOverlay.lnk'))
$oldDirs = @((Join-Path $env:USERPROFILE '.claude\overlay'), (Join-Path $env:LOCALAPPDATA 'ClaudeOverlay'))
$errLog = Join-Path $env:TEMP 'SeeClaudeCode-install.err'

Write-Host '1/4 Stopping a running copy...'
Get-Process SeeClaudeCode, ClaudeOverlay -ErrorAction SilentlyContinue | Stop-Process -Force -ErrorAction SilentlyContinue
Get-Process SeeClaudeCode, ClaudeOverlay -ErrorAction SilentlyContinue | Wait-Process -Timeout 5 -ErrorAction SilentlyContinue

Write-Host '2/4 Removing Claude Code hooks (settings.json is backed up first)...'
if (Test-Path $exe) {
    $p = Start-Process $exe -ArgumentList '--uninstall-hooks' -Wait -PassThru -RedirectStandardError $errLog
    if ($p.ExitCode -ne 0) { throw "Removing hooks failed: $(Get-Content $errLog -Raw)" }
} else {
    Write-Host '   Program not found; remove by hand the hooks whose command contains localhost:47823.'
}

Write-Host '3/4 Removing the logon shortcut...'
foreach ($s in $shortcuts) { if (Test-Path $s) { Remove-Item $s } }

Write-Host "4/4 Removing $dest"
foreach ($d in @($dest) + $oldDirs) { if (Test-Path $d) { Remove-Item $d -Recurse -Force } }

Write-Host ''
Write-Host 'Uninstalled.'
