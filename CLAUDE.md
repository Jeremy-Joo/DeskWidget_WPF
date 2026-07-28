# DeskWidget — 데스크탑 위젯 (WPF)

시계·날씨·Claude 사용량을 띄우는 데스크탑 위젯. 뽀모도로 타이머와 할일/한일 노트 패널 포함.

## 빌드 / 실행

```
dotnet build DeskWidget.csproj    # net10.0-windows
```

## 구조

- `MainWindow.xaml(.cs)` — 위젯 본체 (아날로그 시계 표시 옵션, 노트 패널)
- `SettingsWindow.xaml(.cs)` — 설정 (뽀모도로 시간 등)
- `Services/` — 날씨·사용량 조회

## 주의

- **Claude 사용량 API는 간헐적으로 실패한다.** 이미 최대 3회 재시도가 들어가 있으니
  (transient failure retry) 이 로직을 지우지 말 것.
- 위젯 특성상 항상 떠 있다. 폴링 주기를 줄이면 API 부하/쿼터에 바로 영향이 간다.
