#Requires -Version 5.1
# Compatible with both Windows PowerShell 5.1 and PowerShell 7+.
$ErrorActionPreference = 'Stop'
$env:DOTNET_CLI_TELEMETRY_OPTOUT = '1'
$env:DOTNET_NOLOGO = '1'

$repoRoot = (Resolve-Path (Join-Path $PSScriptRoot '..')).Path
Push-Location $repoRoot
try {
    dotnet format WindowsSolution.slnx --verify-no-changes --severity warn
    if ($LASTEXITCODE -ne 0) { exit $LASTEXITCODE }

    dotnet build WindowsSolution.slnx -c Debug --nologo -p:ModDeployDir=bin/TempDeploy
    exit $LASTEXITCODE
}
finally {
    Pop-Location
}
