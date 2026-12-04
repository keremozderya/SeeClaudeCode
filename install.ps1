# Installs SeeClaudeCode: builds it, adds the Claude Code hooks, starts it now and at every logon.
# Run: powershell -ExecutionPolicy Bypass -File install.ps1
$ErrorActionPreference = 'Stop'

# Not under AppData: when run from a packaged app (e.g. the Claude desktop app) Windows redirects
# new AppData folders into the package, where the Startup shortcut cannot reach them at logon.
$dest = Join-Path $env:USERPROFILE '.claude\SeeClaudeCode'
$exe = Join-Path $dest 'SeeClaudeCode.exe'
$startup = [Environment]::GetFolderPath('Startup')
$shortcut = Join-Path $startup 'SeeClaudeCode.lnk'
$errLog = Join-Path $env:TEMP 'SeeClaudeCode-install.err'

# Earlier versions were called ClaudeOverlay.
$oldDirs = @((Join-Path $env:USERPROFILE '.claude\overlay'), (Join-Path $env:LOCALAPPDATA 'ClaudeOverlay'))
$oldShortcut = Join-Path $startup 'ClaudeOverlay.lnk'

Write-Host '1/4 Stopping a running copy...'
Get-Process SeeClaudeCode, ClaudeOverlay -ErrorAction SilentlyContinue | Stop-Process -Force -ErrorAction SilentlyContinue
Get-Process SeeClaudeCode, ClaudeOverlay -ErrorAction SilentlyContinue | Wait-Process -Timeout 5 -ErrorAction SilentlyContinue

Write-Host "2/4 Building -> $dest"
dotnet publish "$PSScriptRoot\src\ClaudeOverlay\ClaudeOverlay.csproj" -c Release -r win-x64 --self-contained false `
    -p:PublishSingleFile=true -o $dest --nologo -v quiet
if ($LASTEXITCODE -ne 0) { throw 'dotnet publish failed.' }
foreach ($old in $oldDirs) {
    if (Test-Path $old) {
        $pos = Join-Path $old 'position.json'
        if ((Test-Path $pos) -and -not (Test-Path (Join-Path $dest 'position.json'))) { Copy-Item $pos $dest }
        Remove-Item $old -Recurse -Force -ErrorAction SilentlyContinue
    }
}

Write-Host '3/4 Adding Claude Code hooks (settings.json is backed up first)...'
$p = Start-Process $exe -ArgumentList '--install-hooks' -Wait -PassThru -RedirectStandardError $errLog
if ($p.ExitCode -ne 0) { throw "Adding hooks failed: $(Get-Content $errLog -Raw)" }

Write-Host '4/4 Creating the logon shortcut and starting it...'
if (Test-Path $oldShortcut) { Remove-Item $oldShortcut }
$shell = New-Object -ComObject WScript.Shell
$link = $shell.CreateShortcut($shortcut)
$link.TargetPath = $exe
$link.WorkingDirectory = $dest
$link.Description = 'SeeClaudeCode'
$link.Save()
Start-Process $exe

Write-Host ''
Write-Host 'Installed. The mascot appears bottom-right while Claude Code works.'
Write-Host "Uninstall: powershell -ExecutionPolicy Bypass -File `"$PSScriptRoot\uninstall.ps1`""
