# Builds WallNote and packages dist\WallNote-Setup.exe
# Requires: .NET SDK and Inno Setup 6 (https://jrsoftware.org/isinfo.php)
$ErrorActionPreference = 'Stop'
Set-Location $PSScriptRoot

dotnet publish WallNote.csproj -c Release -r win-x64 --self-contained true `
    -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -o publish
if ($LASTEXITCODE -ne 0) { throw "publish failed" }

$iscc = @(
    "$env:LOCALAPPDATA\Programs\Inno Setup 6\ISCC.exe",
    "${env:ProgramFiles(x86)}\Inno Setup 6\ISCC.exe",
    "$env:ProgramFiles\Inno Setup 6\ISCC.exe"
) | Where-Object { Test-Path $_ } | Select-Object -First 1
if (-not $iscc) { throw "Inno Setup 6 not found" }

& $iscc "installer\WallNote.iss"
if ($LASTEXITCODE -ne 0) { throw "installer compile failed" }
Write-Host "Done: dist\WallNote-Setup.exe"
