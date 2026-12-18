param([string]$Configuration = "Release", [switch]$Test)
$ErrorActionPreference = "Stop"
$dotnet = (Get-Command dotnet -ErrorAction SilentlyContinue).Source
if (-not $dotnet) { $dotnet = "$env:LOCALAPPDATA\Microsoft\dotnet\dotnet.exe" }
if (-not (Test-Path $dotnet)) { throw "未找到 dotnet SDK，请先安装 .NET 8 SDK" }
Set-Location $PSScriptRoot
& $dotnet build QuickShot.sln -c $Configuration
if ($LASTEXITCODE -ne 0) { exit $LASTEXITCODE }
if ($Test) { & $dotnet test tests/QuickShot.Tests -c $Configuration --no-build }
exit $LASTEXITCODE
