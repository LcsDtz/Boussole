# Fabrique Boussole.exe : un seul fichier, qui marche sans rien installer d'autre sur le PC.
$ErrorActionPreference = "Stop"
$sortie = Join-Path $PSScriptRoot "dist"
dotnet publish (Join-Path $PSScriptRoot "src\Boussole") -c Release -r win-x64 --self-contained true `
    -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -p:EnableCompressionInSingleFile=true `
    -p:DebugType=none -o $sortie
if ($LASTEXITCODE -ne 0) { throw "La publication a échoué." }
Get-Item (Join-Path $sortie "Boussole.exe") | ForEach-Object { "{0} ({1:N0} Mo)" -f $_.FullName, ($_.Length / 1MB) }
