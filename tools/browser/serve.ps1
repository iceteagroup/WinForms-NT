# Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.
#
# Serves a published WinForms-NT browser app (its wwwroot folder) without Python, with dotnet-serve (docs/WASM.md):
#
#   tools/browser/serve.ps1 samples/NorthwindDashboard.Browser/bin/Release/net10.0/publish/wwwroot [-Port 8080]
#
# then open http://localhost:8080/ in Chrome or Edge. Installs dotnet-serve (a .NET global tool) the first time.
param(
    [Parameter(Mandatory = $true)][string]$Root,
    [int]$Port = 8080
)

$ErrorActionPreference = 'Stop'
if (-not (Get-Command dotnet-serve -ErrorAction SilentlyContinue)) {
    dotnet tool install -g dotnet-serve
}

# -b: brotli (the precompressed .br files of the publish output); -h: no caching while developing.
dotnet serve -d $Root -p $Port -b -h "Cache-Control: no-store"
