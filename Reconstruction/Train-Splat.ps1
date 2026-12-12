
param(
    [Parameter(Mandatory)][string]$Images,
    [Parameter(Mandatory)][string]$Output,
    [ValidateRange(100, 100000)][int]$Steps = 3000,
    [ValidateRange(256, 4000)][int]$ImageSize = 960,
    [switch]$SingleCamera,
    [switch]$OutdoorRefinement
)

$ErrorActionPreference = 'Stop'
$imagesPath = (Resolve-Path -LiteralPath $Images).Path
$outputPath = $ExecutionContext.SessionState.Path.GetUnresolvedProviderPathFromPSPath($Output)
$colmap = Join-Path $PSScriptRoot 'Tools/COLMAP/bin/colmap.exe'
$brush = Join-Path $PSScriptRoot 'Tools/Brush/brush_app.exe'
foreach ($tool in @($colmap, $brush)) {
    if (-not (Test-Path -LiteralPath $tool -PathType Leaf)) { throw "Missing tool: $tool" }
}
if (Test-Path -LiteralPath $outputPath) { throw "Choose a new output folder: $outputPath" }
$imageFiles = Get-ChildItem -LiteralPath $imagesPath -Recurse -File | Where-Object Extension -match '^\.(jpg|jpeg|png)$'
if (@($imageFiles).Count -lt 6) { throw 'Provide at least six overlapping JPG or PNG images.' }

$logs = Join-Path $outputPath 'Logs'
$sparse = Join-Path $outputPath 'Sparse'
$trainingData = Join-Path $outputPath 'TrainingData'
$exportFolder = Join-Path $outputPath 'Export'
$cameraText = Join-Path $outputPath 'CameraText'
$db = Join-Path $outputPath 'features.db'
New-Item -ItemType Directory -Path $logs,$sparse,$trainingData,$exportFolder,$cameraText | Out-Null

function Invoke-ReconstructionStage {
    param([string]$Name, [string]$Program, [string[]]$Arguments)
    $log = Join-Path $logs ($Name + '.log')
    $clock = [Diagnostics.Stopwatch]::StartNew()
    Write-Host "$Name started"
    & $Program @Arguments *> $log
    if ($LASTEXITCODE -ne 0) {
        Get-Content -LiteralPath $log -Tail 20
        throw "$Name failed with exit code $LASTEXITCODE. See $log"
    }
    Write-Host ("{0} completed in {1:N1} s" -f $Name,$clock.Elapsed.TotalSeconds)
}

$threads = [Math]::Max(1, [Math]::Min(10, [Environment]::ProcessorCount))
$extractArgs = @('feature_extractor','--database_path',$db,'--image_path',$imagesPath,
    '--FeatureExtraction.use_gpu','0','--FeatureExtraction.num_threads',"$threads",
    '--FeatureExtraction.max_image_size','1600','--SiftExtraction.max_num_features','4096')
if ($SingleCamera) { $extractArgs += @('--ImageReader.single_camera','1') }
Invoke-ReconstructionStage '01-features' $colmap $extractArgs
Invoke-ReconstructionStage '02-matches' $colmap @('exhaustive_matcher','--database_path',$db,
    '--FeatureMatching.use_gpu','0','--FeatureMatching.num_threads',"$threads")
Invoke-ReconstructionStage '03-camera-poses' $colmap @('mapper','--database_path',$db,'--image_path',$imagesPath,
    '--output_path',$sparse,'--Mapper.num_threads',"$threads",'--Mapper.multiple_models','0')
$model = Join-Path $sparse '0'
if (-not (Test-Path -LiteralPath (Join-Path $model 'images.bin'))) {
    throw 'COLMAP did not register a usable set of viewpoints. See the camera-poses log.'
}
Invoke-ReconstructionStage '04-model-summary' $colmap @('model_analyzer','--path',$model)
Invoke-ReconstructionStage '05-undistort' $colmap @('image_undistorter','--image_path',$imagesPath,'--input_path',$model,
    '--output_path',$trainingData,'--output_type','COLMAP','--max_image_size',"$ImageSize")
Invoke-ReconstructionStage '06-export-camera-poses' $colmap @('model_converter','--input_path',(Join-Path $trainingData 'sparse'),
    '--output_path',$cameraText,'--output_type','TXT')

$previousRustLog = $env:RUST_LOG
$env:RUST_LOG = 'info,wgpu_hal=warn,wgpu_core=warn'
try {
    $brushArgs = @($trainingData,'--total-steps',"$Steps",'--max-resolution',"$ImageSize",
        '--eval-split-every','10','--eval-every',"$Steps",'--eval-save-to-disk',
        '--export-every',"$Steps",'--export-path',$exportFolder,'--export-name','scene.ply')
    if ($OutdoorRefinement) {
        $stopGrowthAt = [Math]::Min(4800, [int]($Steps * .9))
        $brushArgs += @('--max-splats','160000','--refine-every','120','--growth-select-fraction','0.25',
            '--growth-grad-threshold','0.000035','--growth-stop-iter',"$stopGrowthAt")
    }
    else {
        $brushArgs += @('--max-splats','300000')
    }
    Invoke-ReconstructionStage '07-train-and-export' $brush $brushArgs
}
finally {
    $env:RUST_LOG = $previousRustLog
}
$ply = Get-Item -LiteralPath (Join-Path $exportFolder 'scene.ply')
if ($ply.Length -lt 1000) { throw "Exported PLY is unexpectedly small: $($ply.FullName)" }
Get-Content -LiteralPath (Join-Path $logs '04-model-summary.log')
Write-Host "Exported $($ply.FullName)"

