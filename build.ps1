param(
    [string]$Version = "1.3.0",
    [string]$GitHubRepo = "1To-5at0sh1/StageShield-for-Windows",
    [switch]$SelfContained
)

$ErrorActionPreference = "Stop"
Set-Location $PSScriptRoot

$cleanVer = $Version.TrimStart("v", "V")
$outDir = Join-Path $PSScriptRoot "dist\publish"
$releaseDir = Join-Path $PSScriptRoot "dist\release"

Remove-Item -Recurse -Force $outDir, $releaseDir -ErrorAction SilentlyContinue
New-Item -ItemType Directory -Force -Path $releaseDir | Out-Null

$scFlag = if ($SelfContained) { "true" } else { "false" }

Write-Host "================================================================="
Write-Host "  Building StageShield for Windows v$cleanVer (win-x64)"
Write-Host "================================================================="

dotnet publish StageShield.csproj `
    -c Release `
    -r win-x64 `
    --self-contained $scFlag `
    -p:PublishSingleFile=true `
    -p:IncludeNativeLibrariesForSelfExtract=true `
    -p:Version=$cleanVer `
    -p:GITHUB_REPO=$GitHubRepo `
    -o $outDir
if ($LASTEXITCODE -ne 0) { throw "dotnet publish failed with exit code $LASTEXITCODE" }

$exePath = Join-Path $outDir "StageShield.exe"
$prefix = "StageShield-$cleanVer-Windows-x64"
$zipPath = Join-Path $releaseDir "$prefix.zip"
$tarPath = Join-Path $releaseDir "$prefix.tar.gz"
$standaloneExe = Join-Path $releaseDir "$prefix.exe"

Copy-Item $exePath $standaloneExe
Compress-Archive -Path $exePath -DestinationPath $zipPath -Force
tar -czf $tarPath -C $outDir "StageShield.exe"

$hashes = @(
    $standaloneExe,
    $zipPath,
    $tarPath
) | ForEach-Object {
    $h = (Get-FileHash $_ -Algorithm SHA256).Hash.ToLower()
    "$h  $(Split-Path $_ -Leaf)"
}
$hashes | Out-File -FilePath (Join-Path $releaseDir "SHA256SUMS.txt") -Encoding ascii

Write-Host "✅ Release artifacts ready in $releaseDir"
Get-ChildItem $releaseDir | Format-Table Name, Length
