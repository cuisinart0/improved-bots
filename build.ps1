#Requires -Version 7.0
param(
    [ValidateSet("All", "Client", "Server")]
    [string]$Target = "All",
    [ValidateSet("Debug", "Release")]
    [string]$Configuration = "Debug",
    [switch]$StopGame,
    [switch]$NoDeploy
)

$ErrorActionPreference = "Stop"
$env:DOTNET_CLI_TELEMETRY_OPTOUT = "1"
$env:DOTNET_NOLOGO = "1"

Push-Location $PSScriptRoot
try {
    if ($StopGame -and -not $NoDeploy) {
        Stop-Process -Name Barotrauma -Force -ErrorAction SilentlyContinue
        Stop-Process -Name DedicatedServer -Force -ErrorAction SilentlyContinue
        Start-Sleep -Seconds 1
    }

    $extraArgs = @("-c", $Configuration, "--nologo", "-v", "quiet", "-clp:NoSummary")
    if ($NoDeploy) {
        $extraArgs += "-p:ModDeployDir=bin\TempDeploy"
    }

    if ($Target -eq "All" -or $Target -eq "Client") {
        dotnet build "ClientProject\WindowsClient.csproj" @extraArgs
        if ($LASTEXITCODE -ne 0) { exit $LASTEXITCODE }
    }

    if ($Target -eq "All" -or $Target -eq "Server") {
        dotnet build "ServerProject\WindowsServer.csproj" @extraArgs
        if ($LASTEXITCODE -ne 0) { exit $LASTEXITCODE }
    }
} finally {
    Pop-Location
}
