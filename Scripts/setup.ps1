#Requires -Version 5.1
# Compatible with both Windows PowerShell 5.1 and PowerShell 7+.
param(
    [switch]$CheckOnly,
    [switch]$Yes
)

$ErrorActionPreference = 'Continue'
$repoRoot = (Resolve-Path (Join-Path $PSScriptRoot '..')).Path

function Refresh-ProcessPath {
    $machinePath = [System.Environment]::GetEnvironmentVariable('Path', 'Machine')
    $userPath = [System.Environment]::GetEnvironmentVariable('Path', 'User')
    $parts = @()
    if ($machinePath) { $parts += $machinePath }
    if ($userPath) { $parts += $userPath }
    if ($parts.Count -gt 0) {
        $env:Path = ($parts -join ';')
    }
}

function Resolve-Executable {
    param(
        [string]$CommandName,
        [string[]]$FallbackPaths = @()
    )
    $cmd = Get-Command $CommandName -ErrorAction SilentlyContinue | Select-Object -First 1
    if ($cmd -and $cmd.Source) {
        return $cmd.Source
    }
    foreach ($candidate in $FallbackPaths) {
        if ($candidate -and (Test-Path $candidate)) {
            return $candidate
        }
    }
    return $null
}

function Invoke-Probe {
    param(
        [string]$ExePath,
        [string[]]$Arguments
    )
    try {
        $output = & $ExePath @Arguments 2>&1
        return [PSCustomObject]@{
            ExitCode = $LASTEXITCODE
            Output   = @($output | ForEach-Object { $_.ToString() })
        }
    }
    catch {
        return [PSCustomObject]@{
            ExitCode = 1
            Output   = @($_.Exception.Message)
        }
    }
}

function Test-WinGet {
    $exe = Resolve-Executable -CommandName 'winget' -FallbackPaths @(
        (Join-Path $env:LOCALAPPDATA 'Microsoft\WindowsApps\winget.exe')
    )
    $ver = $null
    if ($exe) {
        $probe = Invoke-Probe -ExePath $exe -Arguments @('--version')
        if ($probe.ExitCode -eq 0 -and $probe.Output.Count -gt 0) {
            $ver = ($probe.Output -join ' ').Trim()
        }
    }
    $ok = ($null -ne $exe)
    $detail = if ($ok) { if ($ver) { $ver } else { $exe } } else { 'Install App Installer: https://aka.ms/getwinget' }
    return [PSCustomObject]@{
        Id       = 'winget'
        Name     = 'WinGet'
        Required = 'installed'
        Ok       = $ok
        InfoOnly = $false
        Detail   = $detail
        WingetId = $null
        ExePath  = $exe
    }
}

function Test-Git {
    $exe = Resolve-Executable -CommandName 'git' -FallbackPaths @(
        'C:\Program Files\Git\cmd\git.exe',
        'C:\Program Files (x86)\Git\cmd\git.exe'
    )
    $ver = $null
    if ($exe) {
        $probe = Invoke-Probe -ExePath $exe -Arguments @('--version')
        if ($probe.ExitCode -eq 0 -and $probe.Output.Count -gt 0) {
            $ver = ($probe.Output[0] -replace '^git version\s*', '').Trim()
        }
    }
    $ok = ($null -ne $exe)
    $detail = if ($ok) { if ($ver) { $ver } else { $exe } } else { 'Not found' }
    return [PSCustomObject]@{
        Id       = 'git'
        Name     = 'Git'
        Required = 'installed'
        Ok       = $ok
        InfoOnly = $false
        Detail   = $detail
        WingetId = 'Git.Git'
        ExePath  = $exe
    }
}

function Test-Mise {
    $exe = Resolve-Executable -CommandName 'mise' -FallbackPaths @(
        (Join-Path $env:LOCALAPPDATA 'Microsoft\WinGet\Links\mise.exe'),
        (Join-Path $env:USERPROFILE '.local\bin\mise.exe')
    )
    $ver = $null
    if ($exe) {
        $probe = Invoke-Probe -ExePath $exe -Arguments @('--version')
        if ($probe.ExitCode -eq 0 -and $probe.Output.Count -gt 0) {
            $ver = $probe.Output[0].Trim()
        }
    }
    $ok = ($null -ne $exe)
    $detail = if ($ok) { if ($ver) { $ver } else { $exe } } else { 'Not found' }
    return [PSCustomObject]@{
        Id       = 'mise'
        Name     = 'mise'
        Required = 'installed'
        Ok       = $ok
        InfoOnly = $false
        Detail   = $detail
        WingetId = 'jdx.mise'
        ExePath  = $exe
    }
}

function Test-Pwsh7 {
    $exe = Resolve-Executable -CommandName 'pwsh' -FallbackPaths @(
        (Join-Path $PSHOME 'pwsh.exe'),
        'C:\Program Files\PowerShell\7\pwsh.exe',
        (Join-Path $env:LOCALAPPDATA 'Microsoft\WindowsApps\pwsh.exe')
    )
    $parsedVer = $null
    $rawVer = $null
    if ($exe) {
        $probe = Invoke-Probe -ExePath $exe -Arguments @('--version')
        $line = ($probe.Output -join ' ').Trim()
        if ($line -match '(\d+\.\d+\.\d+)') {
            $rawVer = $Matches[1]
            $parsedVer = [version]$rawVer
        }
    }
    $ok = ($null -ne $parsedVer -and $parsedVer -ge [version]'7.0.0')
    $detail = if ($rawVer) { $rawVer } elseif ($exe) { "Found at $exe (version unknown)" } else { 'Not found' }
    return [PSCustomObject]@{
        Id       = 'pwsh'
        Name     = 'PowerShell 7+'
        Required = '>= 7.0'
        Ok       = $ok
        InfoOnly = $false
        Detail   = $detail
        WingetId = 'Microsoft.PowerShell'
        ExePath  = $exe
    }
}

function Get-DotNetExe {
    return Resolve-Executable -CommandName 'dotnet' -FallbackPaths @(
        'C:\Program Files\dotnet\dotnet.exe'
    )
}

function Test-DotNetSdk {
    $exe = Get-DotNetExe
    $highest = $null
    $highestRaw = $null
    if ($exe) {
        $probe = Invoke-Probe -ExePath $exe -Arguments @('--list-sdks')
        if ($probe.ExitCode -eq 0) {
            foreach ($line in $probe.Output) {
                if ($line -match '^(\d+\.\d+\.\d+)([^\s\[]*)') {
                    $ver = [version]$Matches[1]
                    if ($null -eq $highest -or $ver -gt $highest) {
                        $highest = $ver
                        $highestRaw = ($Matches[1] + $Matches[2]).Trim()
                    }
                }
            }
        }
    }
    $ok = ($null -ne $highest -and $highest -ge [version]'8.0.0')
    $detail = if ($highestRaw) { $highestRaw } elseif ($exe) { 'No SDK >= 8.0 installed' } else { 'dotnet not found' }
    return [PSCustomObject]@{
        Id       = 'dotnet-sdk'
        Name     = '.NET SDK'
        Required = '>= 8.0'
        Ok       = $ok
        InfoOnly = $false
        Detail   = $detail
        WingetId = 'Microsoft.DotNet.SDK.8'
        ExePath  = $exe
    }
}

function Test-DotNetRuntime {
    $exe = Get-DotNetExe
    $highest = $null
    $highestRaw = $null
    if ($exe) {
        $probe = Invoke-Probe -ExePath $exe -Arguments @('--list-runtimes')
        if ($probe.ExitCode -eq 0) {
            foreach ($line in $probe.Output) {
                if ($line -match '^Microsoft\.NETCore\.App\s+(\d+\.\d+\.\d+)([^\s\[]*)') {
                    $ver = [version]$Matches[1]
                    if ($null -eq $highest -or $ver -gt $highest) {
                        $highest = $ver
                        $highestRaw = ($Matches[1] + $Matches[2]).Trim()
                    }
                }
            }
        }
    }
    $ok = ($null -ne $highest -and $highest -ge [version]'8.0.0')
    $detail = if ($highestRaw) { $highestRaw } elseif ($exe) { 'No Microsoft.NETCore.App >= 8.0' } else { 'dotnet not found' }
    return [PSCustomObject]@{
        Id       = 'dotnet-runtime'
        Name     = '.NET Runtime'
        Required = '>= 8.0'
        Ok       = $ok
        InfoOnly = $false
        Detail   = $detail
        WingetId = 'Microsoft.DotNet.SDK.8'
        ExePath  = $exe
    }
}

function Test-WindowsBuild {
    $build = [System.Environment]::OSVersion.Version.Build
    $ok = ($build -ge 19041)
    return [PSCustomObject]@{
        Id       = 'win-build'
        Name     = 'Windows Build'
        Required = '>= 19041'
        Ok       = $ok
        InfoOnly = $false
        Detail   = "Build $build"
        WingetId = $null
        ExePath  = $null
    }
}

function Test-UserBuildData {
    $propsPath = Join-Path $repoRoot 'UserBuildData.props'
    $examplePath = Join-Path $repoRoot 'UserBuildData.props.example'
    $exists = Test-Path $propsPath
    $detail = if ($exists) {
        'UserBuildData.props present'
    }
    elseif (Test-Path $examplePath) {
        'Missing (can copy from UserBuildData.props.example)'
    }
    else {
        'Missing'
    }
    return [PSCustomObject]@{
        Id       = 'user-props'
        Name     = 'UserBuildData.props'
        Required = 'configured'
        Ok       = $exists
        InfoOnly = $false
        Detail   = $detail
        WingetId = $null
        ExePath  = $propsPath
    }
}

function Test-BarotraumaInfo {
    $steamDefault = 'C:\Program Files (x86)\Steam\steamapps\common\Barotrauma\Barotrauma.exe'
    $propsPath = Join-Path $repoRoot 'UserBuildData.props'
    $foundPath = $null

    if (Test-Path $propsPath) {
        try {
            [xml]$xml = Get-Content -Path $propsPath -Raw
            $deployDir = $xml.Project.PropertyGroup.ModDeployDir
            if ($deployDir) {
                $candidateDir = Split-Path -Parent $deployDir
                if ($candidateDir) {
                    $candidateExe = Join-Path $candidateDir 'Barotrauma.exe'
                    if (Test-Path $candidateExe) {
                        $foundPath = $candidateExe
                    }
                }
            }
        }
        catch {
            # Ignore malformed XML during informational check
        }
    }

    if (-not $foundPath -and (Test-Path $steamDefault)) {
        $foundPath = $steamDefault
    }

    $detail = if ($foundPath) { $foundPath } else { 'Not detected at Steam default or ModDeployDir parent (optional for unit tests)' }
    return [PSCustomObject]@{
        Id       = 'barotrauma'
        Name     = 'Barotrauma'
        Required = 'optional'
        Ok       = ($null -ne $foundPath)
        InfoOnly = $true
        Detail   = $detail
        WingetId = $null
        ExePath  = $foundPath
    }
}

function Get-AllChecks {
    return @(
        (Test-WinGet),
        (Test-Git),
        (Test-Mise),
        (Test-Pwsh7),
        (Test-DotNetSdk),
        (Test-DotNetRuntime),
        (Test-WindowsBuild),
        (Test-UserBuildData),
        (Test-BarotraumaInfo)
    )
}

function Write-CheckReport {
    param([object[]]$Checks)

    Write-Host ''
    Write-Host 'ImprovedBots Dev Environment Check' -ForegroundColor Cyan
    Write-Host '----------------------------------' -ForegroundColor Cyan
    foreach ($c in $Checks) {
        if ($c.InfoOnly) {
            $tag = if ($c.Ok) { '[OK]     ' } else { '[INFO]   ' }
            $color = if ($c.Ok) { 'Green' } else { 'DarkGray' }
        }
        else {
            $tag = if ($c.Ok) { '[OK]     ' } else { '[MISSING]' }
            $color = if ($c.Ok) { 'Green' } else { 'Yellow' }
        }
        $wingetNote = if (-not $c.Ok -and $c.WingetId) { " (winget: $($c.WingetId))" } else { '' }
        Write-Host -NoNewline $tag -ForegroundColor $color
        Write-Host ("{0,-20} {1,-11} {2}{3}" -f $c.Name, $c.Required, $c.Detail, $wingetNote)
    }
    Write-Host ''
}

function Confirm-Action {
    param([string]$Prompt)
    if ($Yes) { return $true }
    if ([Console]::IsInputRedirected) { return $false }
    $reply = Read-Host "$Prompt [Y/n]"
    if ([string]::IsNullOrWhiteSpace($reply)) { return $true }
    return ($reply.Trim().ToLowerInvariant() -in @('y', 'yes'))
}

$checks = Get-AllChecks
Write-CheckReport -Checks $checks

$requiredFailed = @($checks | Where-Object { -not $_.InfoOnly -and -not $_.Ok })
if ($CheckOnly) {
    if ($requiredFailed.Count -eq 0) {
        Write-Host 'All required dev tools are installed.' -ForegroundColor Green
        exit 0
    }
    Write-Host ("{0} required check(s) missing or below minimum version." -f $requiredFailed.Count) -ForegroundColor Yellow
    exit 1
}

$installedAny = $false
$installedWingetIds = @{}
$wingetCheck = $checks | Where-Object { $_.Id -eq 'winget' } | Select-Object -First 1
$hasWinGet = ($null -ne $wingetCheck -and $wingetCheck.Ok)

$recheckMap = @{
    'git'            = { Test-Git }
    'mise'           = { Test-Mise }
    'pwsh'           = { Test-Pwsh7 }
    'dotnet-sdk'     = { Test-DotNetSdk }
    'dotnet-runtime' = { Test-DotNetRuntime }
    'user-props'     = { Test-UserBuildData }
}

foreach ($item in $checks) {
    if ($item.InfoOnly -or $item.Ok) { continue }

    if ($recheckMap.ContainsKey($item.Id)) {
        $fresh = & $recheckMap[$item.Id]
        if ($fresh.Ok) { continue }
    }

    if ($item.Id -eq 'user-props') {
        $examplePath = Join-Path $repoRoot 'UserBuildData.props.example'
        $propsPath = Join-Path $repoRoot 'UserBuildData.props'
        if (Test-Path $examplePath) {
            if (Confirm-Action -Prompt 'Create UserBuildData.props from UserBuildData.props.example?') {
                Copy-Item -Path $examplePath -Destination $propsPath
                Write-Host 'Created UserBuildData.props from UserBuildData.props.example.' -ForegroundColor Green
                $installedAny = $true
            }
        }
        continue
    }

    if (-not $item.WingetId) { continue }

    if ($installedWingetIds.ContainsKey($item.WingetId)) { continue }

    if (-not $hasWinGet) {
        Write-Warning "Cannot install $($item.Name) ($($item.WingetId)): winget is not available."
        continue
    }

    if ([Console]::IsInputRedirected -and -not $Yes) {
        Write-Host "Non-interactive input detected; skipping $($item.Name). Run interactively or pass -Yes to install $($item.WingetId)." -ForegroundColor Yellow
        continue
    }

    if (Confirm-Action -Prompt "Install $($item.Name) via winget ($($item.WingetId))?") {
        Write-Host "Installing $($item.WingetId)..." -ForegroundColor Cyan
        & $wingetCheck.ExePath install -e --id $item.WingetId --accept-package-agreements --accept-source-agreements
        if ($LASTEXITCODE -eq 0) {
            $installedWingetIds[$item.WingetId] = $true
            $installedAny = $true
            Refresh-ProcessPath
        }
        else {
            Write-Warning "winget install $($item.WingetId) exited with code $LASTEXITCODE."
        }
    }
}

$miseCheck = Test-Mise
if ($miseCheck.Ok) {
    $null = Invoke-Probe -ExePath $miseCheck.ExePath -Arguments @('trust', $repoRoot)
}

if ($installedAny) {
    $checks = Get-AllChecks
    Write-CheckReport -Checks $checks
    Write-Host 'Note: Restart your terminal if newly installed tools are not yet on PATH.' -ForegroundColor Cyan
}

$gitCheck = $checks | Where-Object { $_.Id -eq 'git' } | Select-Object -First 1
if ($gitCheck -and $gitCheck.Ok) {
    & $gitCheck.ExePath -C $repoRoot config --local core.hooksPath .githooks
    if ($LASTEXITCODE -eq 0) {
        Write-Host 'Configured git core.hooksPath to .githooks.' -ForegroundColor Green
    }
    else {
        Write-Warning "Failed to set git core.hooksPath (exit $LASTEXITCODE)."
    }
}

$finalFailed = @($checks | Where-Object { -not $_.InfoOnly -and -not $_.Ok })
if ($finalFailed.Count -eq 0) {
    Write-Host 'All required dev tools are ready.' -ForegroundColor Green
    exit 0
}

Write-Host ("{0} required check(s) still missing." -f $finalFailed.Count) -ForegroundColor Yellow
exit 1
