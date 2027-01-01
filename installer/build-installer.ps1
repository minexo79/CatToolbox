# Publishes the app and packs it into a setup exe with NSIS.
# Output in publish\installer\ (publish\ is git-ignored):
#   CatToolBox-Setup-<version>.exe            .NET runtime included
#   CatToolBox-Setup-<version>-NoRuntime.exe  with -FrameworkDependent
# Keep this file ASCII only: Windows PowerShell 5.1 reads a BOM-less script in the ANSI code page.
param(
    # Defaults to <VersionPrefix>[-<VersionSuffix>] in Directory.Build.props.
    [string]$Version,
    # Smaller installer, but the PC then needs the .NET 10 Desktop Runtime.
    [switch]$FrameworkDependent,
    [string]$MakeNsis
)

$ErrorActionPreference = 'Stop'
$root = Split-Path $PSScriptRoot -Parent

if (-not $Version) {
    [xml]$props = Get-Content (Join-Path $root 'Directory.Build.props') -Raw
    $Version = "$($props.Project.PropertyGroup.VersionPrefix)".Trim()
    $candidate = "$($props.Project.PropertyGroup.VersionSuffix)".Trim()
    if ($candidate) { $Version = "$Version-$candidate" }
}
if ($Version -notmatch '^\d+\.\d+\.\d+(-[0-9A-Za-z.]+)?$') { throw "Version must be x.y.z or x.y.z-rc1, got '$Version'." }

if (-not $MakeNsis) {
    $found = Get-Command makensis -ErrorAction SilentlyContinue
    if ($found) { $MakeNsis = $found.Source }
    else { $MakeNsis = Join-Path ${env:ProgramFiles(x86)} 'NSIS\makensis.exe' }
}
if (-not (Test-Path $MakeNsis)) { throw 'makensis.exe not found. Install NSIS 3 or pass -MakeNsis <path>.' }

$appDir = Join-Path $root 'publish\app'
$outDir = Join-Path $root 'publish\installer'
if (Test-Path $appDir) { Remove-Item $appDir -Recurse -Force }
New-Item -ItemType Directory -Force $outDir | Out-Null

$selfContained = if ($FrameworkDependent) { 'false' } else { 'true' }
dotnet publish (Join-Path $root 'src\CatToolBox.App') -c Release -r win-x64 --self-contained $selfContained `
    -p:Version=$Version -p:DebugType=none -p:DebugSymbols=false -o $appDir
if ($LASTEXITCODE -ne 0) { throw 'dotnet publish failed.' }

# The uninstaller removes exactly these files, never the whole folder: the user may install
# into a folder that already holds other things.
$files = @(Get-ChildItem $appDir -Recurse -File | ForEach-Object { $_.FullName.Substring($appDir.Length + 1) })
$dirs = @(Get-ChildItem $appDir -Recurse -Directory | ForEach-Object { $_.FullName.Substring($appDir.Length + 1) } |
    Sort-Object Length -Descending)
$lines = @($files | ForEach-Object { 'Delete "$INSTDIR\' + $_ + '"' }) +
    @($dirs | ForEach-Object { 'RMDir "$INSTDIR\' + $_ + '"' })
$fileList = Join-Path $root 'publish\uninstall-files.nsh'
[IO.File]::WriteAllLines($fileList, [string[]]$lines, (New-Object Text.UTF8Encoding $true))

$suffix = if ($FrameworkDependent) { '-NoRuntime' } else { '' }
$setup = Join-Path $outDir "CatToolBox-Setup-$Version$suffix.exe"
& $MakeNsis /INPUTCHARSET UTF8 /V2 "/DVERSION=$Version" "/DAPP_DIR=$appDir" "/DFILE_LIST=$fileList" `
    "/DOUT_FILE=$setup" (Join-Path $PSScriptRoot 'CatToolBox.nsi')
if ($LASTEXITCODE -ne 0) { throw 'makensis failed.' }

Write-Host "Installer: $setup"
