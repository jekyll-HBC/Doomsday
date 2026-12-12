param(
    [Parameter(Mandatory)][string]$Video,
    [Parameter(Mandatory)][ValidateRange(0, 100000)][int]$Start,
    [Parameter(Mandatory)][ValidateRange(10, 90)][int]$Duration,
    [Parameter(Mandatory)][string]$Output
)

$ErrorActionPreference = 'Stop'
$videoPath = (Resolve-Path -LiteralPath $Video).Path
$run = $ExecutionContext.SessionState.Path.GetUnresolvedProviderPathFromPSPath($Output)
if (Test-Path -LiteralPath $run) { throw "Choose a new run directory: $run" }
$ffmpeg = & python -c 'import imageio_ffmpeg; print(imageio_ffmpeg.get_ffmpeg_exe())'
if ($LASTEXITCODE -ne 0) { throw 'FFmpeg was not found through Python imageio_ffmpeg.' }
$colmap = Join-Path $PSScriptRoot 'Tools/COLMAP/bin/colmap.exe'
$frames = Join-Path $run 'Frames'
$db = Join-Path $run 'features.db'
$sparse = Join-Path $run 'Sparse'
New-Item -ItemType Directory -Path $frames, $sparse | Out-Null

function Invoke-Stage {
    param([string]$Name, [string]$Program, [string[]]$Arguments)
    $log = Join-Path $run ($Name + '.log')
    & $Program @Arguments *> $log
    if ($LASTEXITCODE -ne 0) { throw "$Name failed with exit code $LASTEXITCODE. See $log" }
}

Invoke-Stage '00-frames' $ffmpeg @('-hide_banner','-ss',"$Start",'-t',"$Duration",'-i',$videoPath,
    '-map','0:v:0','-an','-vf','fps=3/2,scale=1600:-2','-q:v','3',(Join-Path $frames 'frame_%04d.jpg'))
$files = Get-ChildItem -LiteralPath $frames -Filter '*.jpg' | Sort-Object Name
$times = for ($index = 0; $index -lt $files.Count; $index++) {
    [pscustomobject]@{ frame = $files[$index].Name; video = $videoPath; nominalSeconds = $Start + $index * (2.0 / 3) }
}
$times | Export-Csv -LiteralPath (Join-Path $run 'frame-times.csv') -Encoding utf8
Invoke-Stage '01-features' $colmap @('feature_extractor','--database_path',$db,'--image_path',$frames,
    '--ImageReader.camera_model','SIMPLE_RADIAL','--ImageReader.single_camera','1',
    '--ImageReader.camera_params','900,800,450,0','--FeatureExtraction.use_gpu','0',
    '--FeatureExtraction.num_threads','6','--FeatureExtraction.max_image_size','1600','--SiftExtraction.max_num_features','4096')
Invoke-Stage '02-matches' $colmap @('sequential_matcher','--database_path',$db,
    '--FeatureMatching.use_gpu','0','--FeatureMatching.num_threads','6','--SequentialMatching.overlap','12')
Invoke-Stage '03-mapper' $colmap @('mapper','--database_path',$db,'--image_path',$frames,'--output_path',$sparse,
    '--Mapper.num_threads','6','--Mapper.ba_refine_focal_length','0','--Mapper.ba_refine_extra_params','0')
$models = @(Get-ChildItem -LiteralPath $sparse -Directory)
if (!$models.Count) { throw "COLMAP returned no registered model. See 03-mapper.log in $run." }
foreach ($model in $models) {
    Invoke-Stage ('04-model-' + $model.Name) $colmap @('model_analyzer','--path',$model.FullName)
}
Write-Host "Registered models for $($files.Count) input frames are recorded in $run."
