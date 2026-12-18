param([string]$Configuration = "Release")
$ErrorActionPreference = "Stop"
$dotnet = (Get-Command dotnet -ErrorAction SilentlyContinue).Source
if (-not $dotnet) { $dotnet = "$env:LOCALAPPDATA\Microsoft\dotnet\dotnet.exe" }
Set-Location $PSScriptRoot
& $dotnet publish src/QuickShot -c $Configuration -r win-x64 --self-contained false -o artifacts/publish
Write-Host "发布完成: artifacts/publish（框架依赖，需目标机安装 .NET 8 Desktop Runtime）"
