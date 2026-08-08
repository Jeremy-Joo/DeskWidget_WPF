<#
.SYNOPSIS
    DeskWidget 날씨 위치가 갱신되지 않는 원인을 진단한다.
.USAGE
    저장소 어디서든:
        powershell -ExecutionPolicy Bypass -File scripts\check_weather_location.ps1
#>

$repoRoot = Split-Path -Parent $PSScriptRoot

Write-Host "=== 1) 현재 git 브랜치/커밋 ===" -ForegroundColor Cyan
git -C $repoRoot branch --show-current
git -C $repoRoot log --oneline -1
Write-Host ""

Write-Host "=== 2) 실행 중인 DeskWidget 프로세스 ===" -ForegroundColor Cyan
$procs = Get-Process -Name DeskWidget -ErrorAction SilentlyContinue
if ($procs) {
    $procs | Select-Object Id, StartTime, Path | Format-Table
    Write-Host "-> 실행 중인 프로세스가 있습니다. 새로 빌드했다면 이 프로세스를 종료 후 재실행하세요 (Stop-Process -Id <Id>)." -ForegroundColor Yellow
} else {
    Write-Host "실행 중인 DeskWidget 프로세스 없음"
}
Write-Host ""

Write-Host "=== 3) publish 폴더의 exe가 최신 소스보다 새 것인지 ===" -ForegroundColor Cyan
$exePath = Join-Path $repoRoot "publish\DeskWidget.exe"
if (Test-Path $exePath) {
    $exeTime = (Get-Item $exePath).LastWriteTime
    $srcTime = (Get-Item (Join-Path $repoRoot "Services\WeatherService.cs")).LastWriteTime
    Write-Host "exe 빌드 시각      : $exeTime"
    Write-Host "WeatherService.cs 수정 시각: $srcTime"
    if ($exeTime -lt $srcTime) {
        Write-Host "-> exe가 최신 소스보다 오래됐습니다. 재빌드가 필요합니다 (scripts\deploy_and_autostart.ps1 다시 실행)." -ForegroundColor Yellow
    } else {
        Write-Host "-> exe가 최신 소스 이후에 빌드됨 (정상)"
    }
} else {
    Write-Host "publish\DeskWidget.exe 없음 -> 아직 빌드된 적 없음" -ForegroundColor Yellow
}
Write-Host ""

Write-Host "=== 4) ipwho.is 직접 호출 테스트 ===" -ForegroundColor Cyan
try {
    $resp = Invoke-RestMethod -Uri "https://ipwho.is/" -TimeoutSec 10
    $resp | Select-Object success, city, latitude, longitude, ip | Format-List
    if (-not $resp.success) {
        Write-Host "-> ipwho.is가 success=false를 반환. 이 네트워크에서 IP 위치조회가 막혀있을 수 있습니다." -ForegroundColor Yellow
    }
} catch {
    Write-Host "ipwho.is 호출 실패: $($_.Exception.Message)" -ForegroundColor Red
    Write-Host "-> 방화벽/백신/프록시가 이 요청을 막고 있을 가능성이 높습니다." -ForegroundColor Yellow
}
Write-Host ""

Write-Host "=== 5) 로컬에 저장된 위치 캐시 ===" -ForegroundColor Cyan
$cachePath = Join-Path $env:APPDATA "DeskWidget\location_cache.json"
if (Test-Path $cachePath) {
    Get-Content $cachePath | Write-Host
    Write-Host ""
    Write-Host "-> 이 값이 실제 위치와 다르면, 캐시가 예전 실패 결과(고정 병점)로 굳어있는 것일 수 있습니다."
    Write-Host "   지우고 앱을 재실행하면 다시 조회를 시도합니다: Remove-Item `"$cachePath`"" -ForegroundColor Yellow
} else {
    Write-Host "위치 캐시 파일 없음 (한 번도 저장된 적 없음)"
}
