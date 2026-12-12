param(
    [Parameter(Mandatory)][string]$Images,
    [Parameter(Mandatory)][string]$Model,
    [Parameter(Mandatory)][string]$Output,
    [ValidateRange(100, 100000)][int]$Steps = 1800
)

$ErrorActionPreference = 'Stop'
$imagesPath = (Resolve-Path -LiteralPath $Images).Path
$modelPath = (Resolve-Path -LiteralPath $Model).Path
$run = $ExecutionContext.SessionState.Path.GetUnresolvedProviderPathFromPSPath($Output)
if (Test-Path -LiteralPath $run) { throw "Choose a new run directory: $run" }
$colmap = Join-Path $PSScriptRoot 'Tools/COLMAP/bin/colmap.exe'
$brush = Join-Path $PSScriptRoot 'Tools/Brush/brush_app.exe'
$training = Join-Path $run 'TrainingData'
$export = Join-Path $run 'Export'
$poses = Join-Path $run 'CameraText'
New-Item -ItemType Directory -Path $training, $export, $poses | Out-Null

function Invoke-Stage {
    param([string]$Name, [string]$Program, [string[]]$Arguments)
    $log = Join-Path $run ($Name + '.log')
    & $Program @Arguments *> $log
    if ($LASTEXITCODE -ne 0) { throw "$Name failed with exit code $LASTEXITCODE. See $log" }
}

$settings = [ordered]@{
    Images = $imagesPath
    Model = $modelPath
    Steps = $Steps
    ImageSize = 1200
    EvaluationSplitEvery = 10
    MaxSplats = 160000
}
$settings | ConvertTo-Json | Set-Content -LiteralPath (Join-Path $run 'settings.json') -Encoding utf8
Invoke-Stage '04-model-summary' $colmap @('model_analyzer','--path',$modelPath)
$summary = Get-Content -LiteralPath (Join-Path $run '04-model-summary.log') -Raw
$registered = [regex]::Match($summary, 'Registered images:\s*(\d+)')
$points = [regex]::Match($summary, 'Points:\s*(\d+)')
if (!$registered.Success -or [int]$registered.Groups[1].Value -lt 10 -or
    !$points.Success -or [int]$points.Groups[1].Value -eq 0) {
    throw 'COLMAP model does not have enough viewpoints and triangulated points.'
}
Invoke-Stage '05-undistort' $colmap @('image_undistorter','--image_path',$imagesPath,'--input_path',$modelPath,
    '--output_path',$training,'--output_type','COLMAP','--max_image_size','1200')
Invoke-Stage '06-camera-poses' $colmap @('model_converter','--input_path',(Join-Path $training 'sparse'),
    '--output_path',$poses,'--output_type','TXT')

$previousRustLog = $env:RUST_LOG
$env:RUST_LOG = 'info,wgpu_hal=warn,wgpu_core=warn'
try {
    Invoke-Stage '07-train-and-export' $brush @($training,'--total-steps',"$Steps",'--max-resolution','1200',
        '--eval-split-every','10','--eval-every',"$Steps",'--eval-save-to-disk',
        '--export-every',"$Steps",'--export-path',$export,'--export-name','scene.ply','--max-splats','160000')
}
finally {
    $env:RUST_LOG = $previousRustLog
}
Get-Item -LiteralPath (Join-Path $export 'scene.ply')
