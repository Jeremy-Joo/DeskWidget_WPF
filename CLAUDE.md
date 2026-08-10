# DeskWidget — 데스크탑 위젯 (WPF)

시계·날씨·Claude 사용량을 띄우는 데스크탑 위젯. 뽀모도로 타이머와 할일/한일 노트 패널 포함.

## 빌드 / 실행

```
dotnet build DeskWidget.csproj    # net10.0-windows
```

## 구조

- `MainWindow.xaml(.cs)` — 위젯 본체 (아날로그 시계 표시 옵션, 노트 패널, 뉴스 패널)
- `SettingsWindow.xaml(.cs)` — 설정 (뽀모도로 시간, 날씨 위치, 뉴스 검색어/네이버 API 키 등)
- `Services/ClaudeUsageApiService.cs` — 사용량 조회
- `Services/UsageCache.cs` — 마지막 성공 값 저장
- `Services/WeatherService.cs` · `DailyNotes.cs` · `PomodoroSettings.cs`
- `Services/NewsService.cs` · `NewsSettings.cs` — 뉴스 조회/설정 (아래 "뉴스 표시" 참고)

## 사용량 표시

Anthropic OAuth usage API(`/api/oauth/usage`)를 `~/.claude/.credentials.json`의
액세스 토큰으로 직접 조회한다. 응답에서 쓰는 필드는 둘이다.

| 필드 | 표시 |
|---|---|
| `five_hour.utilization` | 현재 세션 |
| `seven_day.utilization` | 주간 전체 |

`seven_day`는 계정에 따라 **null이거나 아예 없을 수 있어** 방어적으로 읽는다.
(`seven_day_opus` 등 나머지 필드도 대부분 null이다.)

퍼센트 표시는 숫자와 `%` 사이에 공백 두 칸을 둔다 (`20  %`, `0  %`). 붙여 쓰면(`20%`)
숫자 여러 개가 세로로 나열될 때 자릿수가 들쭉날쭉해 보여 가독성이 떨어진다. 공백
한 칸으로는 (특히 위젯이 항상 떠 있는 작은 폰트 크기에서) 눈에 띄는 차이가 안 나서
두 칸으로 늘렸다 (2026-08-10).

## 뉴스 표시

구글 뉴스 RSS(`news.google.com/rss`, 키 불필요)와 네이버 뉴스 검색 API
(`openapi.naver.com/v1/search/news.json`, `SettingsWindow`에서 입력하는 Client
ID/Secret 필요)를 함께 조회해 최신순으로 합쳐 보여준다. 네이버 키가 없으면 구글
결과만 쓴다 — 둘 중 하나가 실패해도 나머지는 그대로 표시한다.

- 한 번에 20개씩 미리 받아 두고 5개만 보여주다가 "더보기"를 누르면 이미 받아 둔
  목록에서 5개씩 더 보여주고, 다 보여줬으면 그때 추가로 조회한다.
- 패널이 접혀 있으면(한 번도 펼쳐본 적 없으면) 30분 주기 자동 새로고침도 건너뛴다 —
  안 보는 패널 때문에 불필요하게 API를 호출하지 않기 위함.
- 항목 클릭 시 기본 브라우저로 링크를 연다.
- 구글 상위 헤드라인은 몇 분 안에는 잘 안 바뀌는 경우가 많아, 새로고침을 눌러도 목록이
  그대로면 "새로고침이 안 된다"고 오해하기 쉽다. 그래서 새로고침 성공 시각을
  `마지막 새로고침 HH:mm:ss`로 남겨 조회 자체는 됐다는 걸 눈으로 확인할 수 있게 했다.

## ⚠️ 조회 실패 시 동작 — 의도된 것이니 바꾸지 말 것

**실패해도 화면을 건드리지 않는다.** 마지막으로 성공한 값이 그대로 남고,
리셋 카운트다운도 계속 흐른다. "조회 실패" 같은 문구를 표시하지 않는다.
사용자가 명시적으로 요구한 동작이다 (2026-07-29).

마지막 값은 `%APPDATA%\DeskWidget\usage_cache.json`에 저장되고 앱 시작 시
첫 조회보다 **먼저** 화면에 적용된다. 껐다 켠 직후 조회가 실패해도 빈 값이 아니라
직전 값이 보이게 하려는 것이다.

한 번도 조회에 성공한 적이 없을 때만 `-`로 비워 둔다.

## 주의

- **Claude 사용량 API는 간헐적으로 실패한다.** 이미 최대 3회 재시도가 들어가 있으니
  (transient failure retry) 이 로직을 지우지 말 것.
- 위젯 특성상 항상 떠 있다. 폴링 주기를 줄이면 API 부하/쿼터에 바로 영향이 간다.
