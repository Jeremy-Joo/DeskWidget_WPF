<#
.SYNOPSIS
    DeskWidget를 빌드하고 Windows 시작 프로그램에 등록한다.

.DESCRIPTION
    - dotnet publish로 self-contained 단일 실행파일을 만든다 (.NET 런타임 설치 불필요,
      "You must install .NET Desktop Runtime" 오류를 피하려고 이렇게 배포한다).
    - 사용자의 시작 프로그램 폴더(shell:startup)에 실행파일 바로가기를 생성한다.
    - 다음 로그인부터 DeskWidget이 자동으로 뜬다.

.USAGE
    저장소 루트(DeskWidget.csproj가 있는 폴더)에서 실행:
        powershell -ExecutionPolicy Bypass -File scripts\deploy_and_autostart.ps1
    지금 바로 실행까지 하려면:
        powershell -ExecutionPolicy Bypass -File scripts\deploy_and_autostart.ps1 -LaunchNow
#>

param(
    [string]$Configuration = "Release",
    [string]$OutDir = "$PSScriptRoot\..\publish",
    [string]$RuntimeIdentifier = "win-x64",
    [switch]$LaunchNow
)

$ErrorActionPreference = "Stop"

$repoRoot = Split-Path -Parent $PSScriptRoot
$csproj = Join-Path $repoRoot "DeskWidget.csproj"
if (-not (Test-Path $csproj)) {
    throw "DeskWidget.csproj를 찾을 수 없습니다. 저장소 구조를 확인하세요: $csproj"
}

Write-Host "1) 빌드 중... ($Configuration, $RuntimeIdentifier, self-contained)"
dotnet publish $csproj -c $Configuration -o $OutDir `
    -r $RuntimeIdentifier `
    --self-contained true `
    -p:PublishSingleFile=true `
    -p:IncludeNativeLibrariesForSelfExtract=true
if ($LASTEXITCODE -ne 0) {
    throw "dotnet publish 실패 (exit code $LASTEXITCODE)"
}

$exePath = Join-Path $OutDir "DeskWidget.exe"
if (-not (Test-Path $exePath)) {
    throw "빌드 결과물을 찾을 수 없습니다: $exePath"
}
Write-Host "   -> $exePath"

Write-Host "2) 시작 프로그램에 등록 중..."
$startupDir = [Environment]::GetFolderPath("Startup")
$shortcutPath = Join-Path $startupDir "DeskWidget.lnk"

$shell = New-Object -ComObject WScript.Shell
$shortcut = $shell.CreateShortcut($shortcutPath)
$shortcut.TargetPath = $exePath
$shortcut.WorkingDirectory = $OutDir
$shortcut.Description = "DeskWidget - clock/weather/Claude usage desktop widget"
$shortcut.Save()
Write-Host "   -> $shortcutPath"

Write-Host ""
Write-Host "완료. 다음 로그인부터 자동으로 실행됩니다."

if ($LaunchNow) {
    Write-Host "3) 지금 실행..."
    Start-Process -FilePath $exePath -WorkingDirectory $OutDir
}
else {
    Write-Host "지금 바로 실행하려면: Start-Process `"$exePath`""
}

Write-Host ""
Write-Host "등록을 되돌리려면 이 파일을 삭제하세요:"
Write-Host "  $shortcutPath"
