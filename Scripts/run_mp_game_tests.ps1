#Requires -Version 7.0
param(
    [string[]]$Name = @(),
    [string[]]$Prefix = @(),
    [switch]$List,
    [switch]$Json,
    [switch]$Build,
    [switch]$KeepOpen,
    [int]$WaitSeconds = 25,
    [int]$MaxSeconds = 1800,
    [int]$ReadyTimeoutSeconds = 90
)

# Starts a local DedicatedServer + Barotrauma client, connects them, starts a sandbox round,
# and runs multiplayer-client scenarios through the client DebugBridge.

$ErrorActionPreference = 'Stop'
$repoRoot = Split-Path $PSScriptRoot -Parent
$clientPort = 17777
$serverPort = 17778
$gameDirCandidates = @(
    "${env:ProgramFiles(x86)}\Steam\steamapps\common\Barotrauma",
    "$env:ProgramFiles\Steam\steamapps\common\Barotrauma"
)
$gameDir = $gameDirCandidates | Where-Object { Test-Path (Join-Path $_ 'DedicatedServer.exe') } | Select-Object -First 1
if (-not $gameDir) { throw 'DedicatedServer.exe was not found in the Steam Barotrauma install.' }

function Wait-Bridge([int]$Port, [int]$TimeoutSeconds) {
    $deadline = (Get-Date).AddSeconds($TimeoutSeconds)
    while ((Get-Date) -lt $deadline) {
        try {
            return Invoke-RestMethod -Uri "http://127.0.0.1:$Port/health" -TimeoutSec 3
        } catch {
            Start-Sleep -Milliseconds 500
        }
    }
    throw "DebugBridge on port $Port did not become ready within $TimeoutSeconds s."
}

function Wait-Status([int]$Port, [scriptblock]$Predicate, [int]$TimeoutSeconds, [string]$Description) {
    $deadline = (Get-Date).AddSeconds($TimeoutSeconds)
    $last = $null
    while ((Get-Date) -lt $deadline) {
        try {
            $last = Invoke-RestMethod -Uri "http://127.0.0.1:$Port/status" -TimeoutSec 3
            if (& $Predicate $last) { return $last }
        } catch {
            # Bridge or round may still be coming up.
        }
        Start-Sleep -Milliseconds 500
    }
    $detail = if ($last) { ($last | ConvertTo-Json -Compress) } else { 'no status' }
    throw "Timed out waiting for $Description. Last status: $detail"
}

function Stop-TestProcesses {
    Get-Process -Name Barotrauma -ErrorAction SilentlyContinue | Stop-Process -Force
    Get-Process -Name DedicatedServer -ErrorAction SilentlyContinue | Stop-Process -Force
}

Push-Location $repoRoot
try {
    if ($Build) {
        & "$repoRoot\build.ps1" -StopGame
        if ($LASTEXITCODE -ne 0) { exit $LASTEXITCODE }
    }

    if (-not $List) {
        Stop-TestProcesses
        Start-Sleep -Seconds 1

        $serverExe = Join-Path $gameDir 'DedicatedServer.exe'
        Start-Process -FilePath $serverExe -WorkingDirectory $gameDir -ArgumentList @('-multiclienttestmode', '-lenienthandshake')
        Wait-Bridge -Port $serverPort -TimeoutSeconds $ReadyTimeoutSeconds | Out-Null

        & "$repoRoot\.agents\skills\launch\scripts\launch.ps1" -TimeoutSeconds $ReadyTimeoutSeconds
        if ($LASTEXITCODE -ne 0) { throw 'Barotrauma client failed to launch.' }
        Wait-Bridge -Port $clientPort -TimeoutSeconds $ReadyTimeoutSeconds | Out-Null

        Invoke-RestMethod -Method Post -Uri "http://127.0.0.1:$clientPort/connect" -ContentType 'application/json' -Body '{"endpoint":"127.0.0.1:27015"}' -TimeoutSec 20 | Out-Null
        Wait-Status -Port $clientPort -TimeoutSeconds $ReadyTimeoutSeconds -Description 'client lobby connection' -Predicate {
            param($status) $status.isConnected -and ($status.inLobby -or $status.hasSession -or $status.isRunning)
        } | Out-Null

        Invoke-RestMethod -Method Post -Uri "http://127.0.0.1:$serverPort/startround" -ContentType 'application/json' -Body '{"sub":"Dugong"}' -TimeoutSec 60 | Out-Null
        Wait-Status -Port $serverPort -TimeoutSeconds $ReadyTimeoutSeconds -Description 'server round start' -Predicate { param($status) $status.isRunning } | Out-Null
        Wait-Status -Port $clientPort -TimeoutSeconds $ReadyTimeoutSeconds -Description 'client round start' -Predicate { param($status) $status.isRunning -and $status.isMultiplayerClient } | Out-Null
        Invoke-RestMethod -Method Post -Uri "http://127.0.0.1:$serverPort/stabilize" -TimeoutSec 20 | Out-Null
    } else {
        Wait-Bridge -Port $clientPort -TimeoutSeconds 5 | Out-Null
    }

    $runnerArgs = @{
        Port = $clientPort
        WaitSeconds = $WaitSeconds
        MaxSeconds = $MaxSeconds
    }
    if ($List) { $runnerArgs.List = $true }
    if ($Json) { $runnerArgs.Json = $true }
    if ($Name.Count -gt 0) { $runnerArgs.Name = $Name }
    if ($Prefix.Count -gt 0) { $runnerArgs.Prefix = $Prefix }

    & "$repoRoot\Scripts\run_game_tests.ps1" @runnerArgs
    exit $LASTEXITCODE
} finally {
    if (-not $KeepOpen -and -not $List) {
        Stop-TestProcesses
    }
    Pop-Location
}
