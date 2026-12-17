# Java와 디컴파일러가 들어 있는 Windows x64 실행 파일 하나를 만든다.
# 사용 예: powershell -NoProfile -ExecutionPolicy Bypass -File .\scripts\publish-portable.ps1
param(
    [string]$Configuration = "Release"
)

$ErrorActionPreference = "Stop"
$root = Split-Path -Parent $PSScriptRoot
$version = "1.0.2"
$publishDir = Join-Path $root "dist\win-x64"
$packageDir = Join-Path $root "dist\DecompDiff-Portable"
$zipPath = Join-Path $root "dist\DecompDiff-Portable-$version-win-x64.zip"
$cacheDir = Join-Path $root "dist\cache"
$project = Join-Path $root "src\DecompDiff.App\DecompDiff.App.csproj"
$profile = Join-Path $root "src\DecompDiff.App\Properties\PublishProfiles\Portable-win-x64.pubxml"

function Write-Step([string]$message) {
    Write-Host ""
    Write-Host "== $message"
}

function Get-TemurinJre {
    New-Item -ItemType Directory -Force -Path $cacheDir | Out-Null
    $api = "https://api.adoptium.net/v3/assets/feature_releases/17/ga?architecture=x64&image_type=jre&os=windows&vendor=eclipse&heap_size=normal&jvm_impl=hotspot&page_size=1"
    Write-Step "Eclipse Temurin 17 JRE 정보 확인"
    $release = Invoke-RestMethod -Uri $api
    $binary = $release[0].binaries | Where-Object { $_.image_type -eq "jre" -and $_.os -eq "windows" } | Select-Object -First 1
    if ($null -eq $binary) { throw "Temurin JRE 바이너리 정보를 찾지 못했습니다." }
    $package = $binary.package
    $zip = Join-Path $cacheDir $package.name
    $expected = $package.checksum
    if (-not (Test-Path $zip) -or (Get-FileHash -Algorithm SHA256 $zip).Hash.ToLowerInvariant() -ne $expected.ToLowerInvariant()) {
        Write-Host "다운로드: $($package.link)"
        $previous = $ErrorActionPreference
        $ErrorActionPreference = "Continue"
        & curl.exe -L --fail --retry 3 -o $zip $package.link
        $curlExit = $LASTEXITCODE
        $ErrorActionPreference = $previous
        if ($curlExit -ne 0) { throw "JRE 다운로드에 실패했습니다." }
        $actual = (Get-FileHash -Algorithm SHA256 $zip).Hash
        if ($actual.ToLowerInvariant() -ne $expected.ToLowerInvariant()) {
            throw "JRE 체크섬이 일치하지 않습니다. 기대 $expected 실제 $actual"
        }
    }
    $semver = $binary.version.semver
    if ([string]::IsNullOrWhiteSpace($semver)) { $semver = $release[0].release_name }
    if ([string]::IsNullOrWhiteSpace($semver)) { $semver = $package.name }
    [pscustomobject]@{
        Zip = $zip
        Version = [string]$semver
        Link = $package.link
        Sha256 = $expected
    }
}

$jre = Get-TemurinJre
$note = Join-Path $cacheDir "JAVA-RUNTIME.txt"
Set-Content -Encoding UTF8 -Path $note -Value @"
Java 런타임: Eclipse Temurin $($jre.Version) JRE, Windows x64
다운로드: $($jre.Link)
SHA256: $($jre.Sha256)
라이선스: GNU GPL 2.0 with Classpath Exception. 전문은 runtime\legal 에 있습니다.
소스 코드: https://adoptium.net/temurin/releases/?version=17
이 배포본은 Temurin 바이너리를 수정하지 않고 포함합니다.
처음 실행할 때 %LocalAppData%\DecompDiff\runtime-bundle 에 풉니다.
"@

Write-Step "단일 실행 파일 게시 $($jre.Version)"
if (Test-Path $publishDir) { Remove-Item $publishDir -Recurse -Force }
$previous = $ErrorActionPreference
$ErrorActionPreference = "Continue"
dotnet publish $project -c $Configuration /p:PublishProfile=Portable-win-x64 /p:BundleRuntimeZip="$($jre.Zip)" /p:BundleRuntimeNote="$note"
$publishExit = $LASTEXITCODE
$ErrorActionPreference = $previous
if ($publishExit -ne 0) { throw "dotnet publish 가 실패했습니다." }

$publishedExe = Join-Path $publishDir "CS.Decomp.exe"
if (-not (Test-Path $publishedExe)) { throw "게시 출력에 CS.Decomp.exe 가 없습니다." }
$runtimeConfig = Join-Path $root "src\DecompDiff.App\bin\$Configuration\net10.0-windows\win-x64\CS.Decomp.runtimeconfig.json"
if (-not (Test-Path $runtimeConfig)) { throw ".NET 런타임 구성을 찾지 못했습니다." }
$runtimeText = Get-Content $runtimeConfig -Raw
if ($runtimeText -notmatch '"version": "10.0.16"') { throw ".NET 런타임이 10.0.16이 아닙니다." }
if (Test-Path (Join-Path $publishDir "tools")) { throw "단일 실행 파일 옆에 tools 폴더가 있습니다." }
if (Test-Path (Join-Path $publishDir "runtime")) { throw "단일 실행 파일 옆에 runtime 폴더가 있습니다." }

$singleExe = Join-Path $root "dist\CS.Decomp.exe"
Copy-Item $publishedExe $singleExe -Force
if (Test-Path $packageDir) { Remove-Item $packageDir -Recurse -Force }
if (Test-Path $zipPath) { Remove-Item $zipPath -Force }

$exeInfo = Get-Item $singleExe
if ($exeInfo.Length -lt 80MB) { throw "EXE에 Java 런타임이 포함되지 않은 것으로 보입니다. 크기 $($exeInfo.Length)" }
Write-Host "EXE $singleExe"
Write-Host "EXE $($exeInfo.Length) bytes"
Write-Host "JRE $($jre.Version) $($jre.Sha256)"
