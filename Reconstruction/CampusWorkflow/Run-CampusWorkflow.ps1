param(
    [ValidateSet('Base', 'AssembleAndVerify', 'Verify', 'Windows', 'Smoke')]
    [string]$Stage = 'AssembleAndVerify',
    [string]$Unity = 'D:/Unity/Hub/Editor/2022.3.62f3c1/Editor/Unity.exe'
)

$ErrorActionPreference = 'Stop'
$project = (Resolve-Path -LiteralPath (Join-Path $PSScriptRoot '../..')).Path
$logs = Join-Path $PSScriptRoot 'Logs'
New-Item -Path $logs -ItemType Directory -Force | Out-Null
$log = Join-Path $logs ($Stage + '.log')
if ($Stage -eq 'Smoke') {
    $game = (Resolve-Path -LiteralPath (Join-Path $project 'Builds/CampusWorkflow/DoomsdayCampus.exe')).Path
    $gameArgs = @('-batchmode', '-force-d3d12', '-logFile', ('"' + $log + '"'))
    $player = Start-Process -FilePath $game -WorkingDirectory (Split-Path $game) `
        -ArgumentList $gameArgs -WindowStyle Hidden -PassThru
    try {
        if ($player.WaitForExit(10000)) {
            throw "Campus preview quit early with exit $($player.ExitCode). Log at $log"
        }
        $playerText = Get-Content -LiteralPath $log -Raw
        if ($playerText -notmatch 'Version:\s+Direct3D 12' -or $playerText -notmatch '\[PhysX\] Initialized' -or
            $playerText -match 'Unhandled Exception|Shader error in|NullReferenceException|Fatal Error') {
            throw "Preview did not log a clean Direct3D 12 and PhysX startup. Log at $log"
        }
        Write-Output "Windows preview started on DX12 and remained running for 10 seconds. Log at $log"
    } finally {
        if (-not $player.HasExited -and (-not $player.CloseMainWindow() -or -not $player.WaitForExit(3500))) {
            $player.Kill()
            $player.WaitForExit(5000) | Out-Null
        }
    }
    return
}

$editor = (Resolve-Path -LiteralPath $Unity).Path
$method = switch ($Stage) {
    'Base' { 'FullCampusBaseBuild.Build' }
    'AssembleAndVerify' { 'CampusWorkflowBuild.BuildAndVerify' }
    'Verify' { 'CampusWorkflowBuild.VerifySavedScene' }
    'Windows' { 'CampusWorkflowBuild.BuildWindowsPlayer' }
}
$unityArgs = @('-batchmode', '-projectPath', ('"' + $project + '"'), '-executeMethod', $method,
               '-logFile', ('"' + $log + '"'))
if ($Stage -eq 'Base') {
    $unityArgs += @('-nographics', '-quit')
} elseif ($Stage -eq 'Windows') {
    $unityArgs += @('-force-d3d12', '-quit')
} else {
    $unityArgs += '-force-d3d12'
}

$process = Start-Process -FilePath $editor -ArgumentList $unityArgs -WorkingDirectory $project `
    -WindowStyle Hidden -Wait -PassThru
if ($process.ExitCode -ne 0 -or (Select-String -LiteralPath $log -Pattern 'Shader error in|error CS\d{4}' -Quiet)) {
    if (Test-Path -LiteralPath $log) {
        Get-Content -LiteralPath $log -Tail 35
    }
    throw "Unity stage $Stage failed verification (exit $($process.ExitCode)). Log at $log"
}
Write-Output "Unity stage $Stage completed. Log at $log"
