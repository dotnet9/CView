# CView 打包:发布单目录应用 + 随包资产(ffmpeg / SigLIP2 模型)→ zip。
# 用法:pwsh build.ps1            # 常规打包
#       pwsh build.ps1 -FetchFfmpeg   # 先自动补 ffmpeg 再打包
param(
    [switch]$FetchFfmpeg
)

$ErrorActionPreference = "Stop"
$version = "0.0.1"

if ($FetchFfmpeg -and -not (Test-Path "Vendor/ffmpeg/ffmpeg.exe")) {
    pwsh tools/fetch-ffmpeg.ps1
}

# SigLIP2 视觉模型:有就随包,没有也能跑(智能功能自动降级)。
$visionModel = "Vendor/models/siglip2/vision_model_fp16.onnx"
if (-not (Test-Path $visionModel)) {
    Write-Host "提示:未找到视觉模型,智能标签功能将不可用。可用 hf-mirror 断点续传:"
    Write-Host "  curl -L -C - -o $visionModel https://hf-mirror.com/onnx-community/siglip2-base-patch16-256-ONNX/resolve/main/onnx/vision_model_fp16.onnx"
}

dotnet publish src/CView.App -c Release -r win-x64 --self-contained false `
    -o build/publish -p:PublishSingleFile=false
if ($LASTEXITCODE -ne 0) { throw "发布失败" }

$stage = "build/CView-$version-win64"
Remove-Item -Recurse -Force $stage -ErrorAction SilentlyContinue
New-Item -ItemType Directory -Force -Path $stage | Out-Null

# 应用本体(排除不再需要的 pdb)
Copy-Item "build/publish/*" $stage -Exclude "*.pdb" -Recurse

# 随包 ffmpeg(播放与转封装)
if (Test-Path "Vendor/ffmpeg/ffmpeg.exe") {
    New-Item -ItemType Directory -Force -Path "$stage/Vendor/ffmpeg" | Out-Null
    Copy-Item "Vendor/ffmpeg/*.exe" "$stage/Vendor/ffmpeg/"
}

# 随包视觉模型(端侧智能)
if (Test-Path $visionModel) {
    New-Item -ItemType Directory -Force -Path "$stage/Vendor/models/siglip2" | Out-Null
    Copy-Item $visionModel "$stage/Vendor/models/siglip2/"
}

Compress-Archive -Path $stage -DestinationPath "$stage.zip" -Force
Write-Host "打包完成:$stage.zip"
