# Builds the stand-alone SeeClaudeCode.exe (no .NET install needed) and, with -Publish, creates the GitHub release.
# Run: powershell -ExecutionPolicy Bypass -File release.ps1 -Version 1.0.0 [-Publish]
param(
    [Parameter(Mandatory = $true)][string]$Version,
    [switch]$Publish
)
$ErrorActionPreference = 'Stop'
if ($Version -notmatch '^\d+\.\d+\.\d+$') { throw 'Version must look like 1.2.3' }
$dist = Join-Path $PSScriptRoot 'dist'

Write-Host '1/3 Running tests...'
dotnet test "$PSScriptRoot" --nologo -v quiet
if ($LASTEXITCODE -ne 0) { throw 'Tests failed.' }

Write-Host "2/3 Building v$Version -> $dist"
if (Test-Path $dist) { Remove-Item $dist -Recurse -Force }
dotnet publish "$PSScriptRoot\src\ClaudeOverlay\ClaudeOverlay.csproj" -c Release -r win-x64 --self-contained true `
    -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -p:EnableCompressionInSingleFile=true `
    -p:DebugType=none -p:Version=$Version -o $dist --nologo -v quiet
if ($LASTEXITCODE -ne 0) { throw 'dotnet publish failed.' }
$exe = Join-Path $dist 'SeeClaudeCode.exe'
$hash = (Get-FileHash $exe -Algorithm SHA256).Hash.ToLower()
Write-Host ("   {0:N1} MB, sha256 {1}" -f ((Get-Item $exe).Length / 1MB), $hash)

if ($Publish) {
    Write-Host "3/3 Publishing release v$Version on GitHub..."
    $notes = Join-Path $dist 'notes.md'
    @"
Download **SeeClaudeCode.exe**, run it and click **Install**. No .NET install is needed.

Windows SmartScreen may warn because the exe is not code-signed: choose *More info* > *Run anyway*.
Installed copies update themselves (Settings > Automatic updates).

SHA-256: ``$hash``

Not an official product: an independent fan project, not made or endorsed by Anthropic.
"@ | Set-Content $notes -Encoding utf8
    gh release create "v$Version" $exe --title "SeeClaudeCode v$Version" --notes-file $notes
    if ($LASTEXITCODE -ne 0) { throw 'gh release create failed.' }
} else {
    Write-Host '3/3 Skipped publishing (add -Publish to create the GitHub release).'
}
