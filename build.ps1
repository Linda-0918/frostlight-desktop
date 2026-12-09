param(
    [string]$OutputDirectory = (Join-Path $PSScriptRoot 'dist')
)

$ErrorActionPreference = 'Stop'
$sourceDirectory = Join-Path $PSScriptRoot 'src'
$compiler = Join-Path $env:SystemRoot 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
if (-not (Test-Path -LiteralPath $compiler -PathType Leaf)) {
    throw 'The .NET Framework 4.x C# compiler was not found. Build on a 64-bit Windows 10/11 machine.'
}

$null = New-Item -ItemType Directory -Force -Path $OutputDirectory
$destination = (Resolve-Path -LiteralPath $OutputDirectory).Path
$executable = Join-Path $destination 'FrostlightDesktop.exe'
$manifest = Join-Path $sourceDirectory 'app.manifest'
$icon = Join-Path $PSScriptRoot 'assets\frostlight.ico'
$sourceFiles = @(Get-ChildItem -LiteralPath $sourceDirectory -Filter '*.cs' -File |
    Sort-Object Name | ForEach-Object { $_.FullName })

& $compiler /nologo /target:winexe /platform:x64 /langversion:5 /codepage:65001 /optimize+ /warnaserror+ `
    "/out:$executable" "/win32manifest:$manifest" "/win32icon:$icon" `
    /reference:System.Drawing.dll /reference:System.Windows.Forms.dll @sourceFiles
if ($LASTEXITCODE -ne 0) {
    throw "Build failed (exit $LASTEXITCODE)."
}
$wallpapers = Join-Path $PSScriptRoot 'assets\wallpapers'
$wallpaperDestination = Join-Path $destination 'assets\wallpapers'
$null = New-Item -ItemType Directory -Force -Path $wallpaperDestination
Get-ChildItem -LiteralPath $wallpapers -File | Copy-Item -Destination $wallpaperDestination -Force
Write-Output $executable
