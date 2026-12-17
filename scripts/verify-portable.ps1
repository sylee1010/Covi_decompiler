# 배포 폴더를 공백이 있는 경로에 풀고, 시스템 Java와 dotnet을 PATH에서 뺀 뒤 검사한다.
param(
    [string]$ExePath = ""
)

$ErrorActionPreference = "Stop"
$root = Split-Path -Parent $PSScriptRoot
if ([string]::IsNullOrWhiteSpace($ExePath)) {
    $ExePath = Join-Path $root "dist\CS.Decomp.exe"
}
$log = Join-Path $root "dist\verify-result.txt"
New-Item -ItemType Directory -Force -Path (Split-Path $log) | Out-Null
Remove-Item $log -ErrorAction SilentlyContinue

function Log([string]$message) {
    Write-Host $message
    Add-Content -Encoding UTF8 -Path $log -Value $message
}

function Quote-Arg([string]$value) {
    if ($value -match '[\s"]') { return '"' + ($value.Replace('"', '\"')) + '"' }
    return $value
}

function Invoke-Clean([string]$fileName, [string]$arguments, [string]$workingDirectory) {
    $psi = New-Object System.Diagnostics.ProcessStartInfo
    $psi.FileName = $fileName
    $psi.Arguments = $arguments
    $psi.WorkingDirectory = $workingDirectory
    $psi.UseShellExecute = $false
    $psi.RedirectStandardOutput = $true
    $psi.RedirectStandardError = $true
    $psi.CreateNoWindow = $true
    $psi.EnvironmentVariables["PATH"] = "C:\Windows\System32;C:\Windows"
    $psi.EnvironmentVariables["JAVA_HOME"] = ""
    $psi.EnvironmentVariables["DOTNET_ROOT"] = ""
    $psi.EnvironmentVariables["DOTNET_MULTILEVEL_LOOKUP"] = "0"
    $process = [System.Diagnostics.Process]::Start($psi)
    $stdout = $process.StandardOutput.ReadToEnd()
    $stderr = $process.StandardError.ReadToEnd()
    $process.WaitForExit()
    [pscustomobject]@{ ExitCode = $process.ExitCode; StdOut = $stdout; StdErr = $stderr }
}

if (-not (Test-Path $ExePath)) {
    throw "배포 실행 파일이 없습니다: $ExePath"
}

$verifyRoot = Join-Path $root "dist\verify\공백 경로"
if (Test-Path $verifyRoot) { Remove-Item $verifyRoot -Recurse -Force }
New-Item -ItemType Directory -Force -Path $verifyRoot | Out-Null
$staged = Join-Path $verifyRoot "CS.Decomp.exe"
Copy-Item $ExePath $staged
Log "STAGED $staged"

$bundle = Join-Path $env:LOCALAPPDATA "DecompDiff\runtime-bundle"
$java = Join-Path $bundle "runtime\bin\java.exe"

$javac = Get-Command javac -ErrorAction SilentlyContinue
if ($null -eq $javac) {
    $known = "C:\eGovFrame-3.5.1\bin\zulu8.31.0.1-jdk8.0.181\bin\javac.exe"
    if (Test-Path $known) { $javacPath = $known } else { throw "검증용 class를 만들 javac를 찾지 못했습니다." }
} else {
    $javacPath = $javac.Source
}
$classDir = Join-Path $verifyRoot "샘플 클래스"
New-Item -ItemType Directory -Force -Path $classDir | Out-Null
$source = Join-Path $root "tests\fixtures\java\korean\Greeting.java"
& $javacPath -encoding UTF-8 -d $classDir $source
if ($LASTEXITCODE -ne 0) { throw "검증용 class 컴파일에 실패했습니다." }
$classFile = Join-Path $classDir "sample\Greeting.class"

Add-Type -AssemblyName UIAutomationClient
Add-Type @"
using System;
using System.Runtime.InteropServices;
public static class PortableVerifyWin32 {
  [DllImport("user32.dll")] public static extern int GetWindowLong(IntPtr h, int n);
  [DllImport("user32.dll")] public static extern bool SetForegroundWindow(IntPtr h);
  public const int GWL_STYLE = -16;
}
"@

$settings = Join-Path $env:LOCALAPPDATA "DecompDiff\settings.json"
$settingsBackup = $settings + ".portable-verify-bak"
$movedSettings = $false
if (Test-Path $settings) {
    Move-Item $settings $settingsBackup -Force
    $movedSettings = $true
}

function Find-EnvText($window) {
    $cond = New-Object System.Windows.Automation.PropertyCondition ([System.Windows.Automation.AutomationElement]::AutomationIdProperty, "EnvironmentText")
    $element = $window.FindFirst([System.Windows.Automation.TreeScope]::Descendants, $cond)
    if ($null -eq $element) { return "" }
    return $element.Current.Name
}

function Start-App([string]$exe) {
    $psi = New-Object System.Diagnostics.ProcessStartInfo
    $psi.FileName = $exe
    $psi.WorkingDirectory = Split-Path $exe
    $psi.UseShellExecute = $false
    $psi.EnvironmentVariables["PATH"] = "C:\Windows\System32;C:\Windows"
    $psi.EnvironmentVariables["JAVA_HOME"] = ""
    $psi.EnvironmentVariables["DOTNET_ROOT"] = ""
    $psi.EnvironmentVariables["DOTNET_MULTILEVEL_LOOKUP"] = "0"
    return [System.Diagnostics.Process]::Start($psi)
}

try {
    $app = Start-App $staged
    $window = $null
    $text = ""
    $deadline = (Get-Date).AddSeconds(180)
    while ((Get-Date) -lt $deadline) {
        Start-Sleep -Milliseconds 500
        if ($app.HasExited) { throw "프로그램이 바로 종료되었습니다. 코드 $($app.ExitCode)" }
        $title = (Get-Process -Id $app.Id -ErrorAction SilentlyContinue).MainWindowTitle
        if ($title -notlike "CS.Decomp*") { continue }
        [PortableVerifyWin32]::SetForegroundWindow($app.MainWindowHandle) | Out-Null
        $root = [System.Windows.Automation.AutomationElement]::RootElement
        $cond = New-Object System.Windows.Automation.PropertyCondition ([System.Windows.Automation.AutomationElement]::NameProperty, $title)
        $window = $root.FindFirst([System.Windows.Automation.TreeScope]::Children, $cond)
        if ($null -eq $window) { continue }
        $text = Find-EnvText $window
        if ($text -match "runtime") { break }
    }
    Log "WINDOW $($app.MainWindowTitle)"
    Log "ENVIRONMENT $text"
    if ($text -notmatch [regex]::Escape($java)) { throw "환경 안내에 포함된 Java 경로가 없습니다: $text" }
    if ($text -match "eGovFrame|zulu8") { throw "시스템 Java를 사용했습니다: $text" }
    $fileVersion = [Diagnostics.FileVersionInfo]::GetVersionInfo($staged).FileVersion
    Log "FILE_VERSION $fileVersion"

    Stop-Process -Id $app.Id -Force
    Start-Sleep -Milliseconds 400

    $versionRun = Invoke-Clean $java "-version" $verifyRoot
    Log "JAVA_VERSION_EXIT $($versionRun.ExitCode)"
    Log ("JAVA_VERSION " + (($versionRun.StdErr + $versionRun.StdOut) -replace '\s+', ' ').Trim())
    if ($versionRun.ExitCode -ne 0) { throw "포함된 Java 실행에 실패했습니다." }

    $decompileOut = Join-Path $verifyRoot "디컴파일 결과"
    New-Item -ItemType Directory -Force -Path $decompileOut | Out-Null
    $cfr = Join-Path $bundle "tools\decompiler\cfr-0.152.jar"
    $cfrArgs = "-Dfile.encoding=UTF-8 -jar $(Quote-Arg $cfr) $(Quote-Arg $classFile) --outputdir $(Quote-Arg $decompileOut) --outputencoding UTF-8 --silent true --hideutf false"
    $cfrRun = Invoke-Clean $java $cfrArgs $verifyRoot
    Log "CFR_EXIT $($cfrRun.ExitCode)"
    $javaSource = Join-Path $decompileOut "sample\Greeting.java"
    if (-not (Test-Path $javaSource)) { throw "CFR 결과 파일이 없습니다. $($cfrRun.StdErr)" }
    $sourceText = [IO.File]::ReadAllText($javaSource)
    if ($sourceText -notmatch "안녕하세요") { throw "한글 리터럴이 디컴파일 결과에 없습니다." }
    Log "CFR_KOREAN_PATH_OK"

    $vineOut = Join-Path $verifyRoot "vineflower 결과"
    New-Item -ItemType Directory -Force -Path $vineOut | Out-Null
    $vine = Join-Path $bundle "tools\decompiler\vineflower-1.12.0.jar"
    $vineArgs = "-Dfile.encoding=UTF-8 -jar $(Quote-Arg $vine) $(Quote-Arg $classFile) $(Quote-Arg $vineOut)"
    $vineRun = Invoke-Clean $java $vineArgs $verifyRoot
    $vineJava = Get-ChildItem $vineOut -Recurse -Filter *.java | Select-Object -First 1
    if ($null -eq $vineJava) { throw "Vineflower 결과가 없습니다. $($vineRun.StdErr)" }
    Log "VINEFLOWER_OK $($vineJava.FullName)"
}
finally {
    Get-Process "CS.Decomp" -ErrorAction SilentlyContinue | Stop-Process -Force
    if ($movedSettings -and (Test-Path $settingsBackup)) {
        if (Test-Path $settings) { Remove-Item $settings -Force }
        Move-Item $settingsBackup $settings -Force
    }
}

$defender = Get-Command Get-MpThreatDetection -ErrorAction SilentlyContinue
if ($null -ne $defender) {
    $threats = @(Get-MpThreatDetection -ErrorAction SilentlyContinue | Where-Object { $_.Resources -match "CS\.Decomp" })
    Log ("DEFENDER_MATCHES " + $threats.Count)
} else {
    Log "DEFENDER_CMD_UNAVAILABLE"
}
Log "VERIFY_OK"
