using System.Diagnostics;
using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Shapes;
using System.Windows.Threading;
using DeskWidget.Services;

namespace DeskWidget;

public partial class MainWindow : Window
{
    private readonly ClaudeUsageApiService _usageApiService = new();
    private readonly WeatherService _weatherService = new();
    private WeatherSettings _weatherSettings = WeatherSettings.Load();

    private readonly NewsService _newsService = new();
    private NewsSettings _newsSettings = NewsSettings.Load();
    private List<NewsItem> _newsPool = new();
    private int _newsShown = 5;
    private bool _newsExpanded;
    private bool _newsRefreshing;

    private record NewsItemView(string Title, string Subtitle, string Link);

    private DateTime? _resetAtLocal;         // 시계 틱에서 리셋 카운트다운 갱신용
    private DateTime? _weeklyResetAtLocal;
    private bool _usageRefreshing;

    // 조회 실패 시 마지막으로 성공한 값을 그대로 계속 보여준다.
    private ClaudeUsage? _lastUsage;

    // 뽀모도로
    private const int SessionsBeforeLongBreak = 4;

    private PomodoroSettings _pomodoroSettings = PomodoroSettings.Load();
    private readonly DispatcherTimer _pomodoroTimer = new() { Interval = TimeSpan.FromSeconds(1) };
    private PomodoroPhase _pomodoroPhase = PomodoroPhase.Work;
    private TimeSpan _pomodoroRemaining;
    private int _completedWorkSessions;
    private bool _pomodoroRunning;

    private enum PomodoroPhase { Work, ShortBreak, LongBreak }

    private bool _showAnalogClock;

    private readonly DailyNotes _notes = DailyNotes.Load();
    private bool _notesExpanded;

    public MainWindow()
    {
        InitializeComponent();
        BuildAnalogClockTicks();
        TodoList.ItemsSource = _notes.Todos;
        DoneList.ItemsSource = _notes.Dones;
        Loaded += MainWindow_Loaded;
    }

    private void BuildAnalogClockTicks()
    {
        const double center = 60, outerR = 54;
        for (var i = 0; i < 12; i++)
        {
            var angle = i * 30 * Math.PI / 180;
            var innerR = i % 3 == 0 ? 44 : 50;
            var tick = new Line
            {
                X1 = center + innerR * Math.Sin(angle),
                Y1 = center - innerR * Math.Cos(angle),
                X2 = center + outerR * Math.Sin(angle),
                Y2 = center - outerR * Math.Cos(angle),
                Stroke = Brushes.White,
                StrokeThickness = i % 3 == 0 ? 2 : 1,
                Opacity = 0.6,
            };
            AnalogClockCanvas.Children.Insert(0, tick);
        }
    }

    private void MainWindow_Loaded(object sender, RoutedEventArgs e)
    {
        // 우측 상단에 배치
        var area = SystemParameters.WorkArea;
        Left = area.Right - ActualWidth - 8;
        Top = area.Top + 8;

        UpdateClock();
        StartTimer(TimeSpan.FromSeconds(1), (_, _) => UpdateClock());
        StartTimer(TimeSpan.FromMinutes(1), async (_, _) => await RefreshUsageAsync());
        StartTimer(TimeSpan.FromMinutes(30), async (_, _) => await RefreshWeatherAsync());
        // 패널을 펼쳐 본 적이 있을 때만 주기적으로 새로고침한다 (접혀 있으면 API 호출 안 함).
        StartTimer(TimeSpan.FromMinutes(30), async (_, _) => { if (_newsExpanded) await RefreshNewsAsync(); });

        // 첫 조회 전에 지난 실행에서 저장해 둔 값을 먼저 띄운다.
        // 앱을 켜자마자 조회가 실패해도 빈 값이 아니라 직전 값이 보이게 하려는 것.
        if (UsageCache.Load() is UsageCache cached)
        {
            _lastUsage = cached.ToUsage();
            ApplyUsage(_lastUsage);
        }

        _ = RefreshUsageAsync();
        _ = RefreshWeatherAsync();

        _pomodoroRemaining = DurationFor(_pomodoroPhase);
        _pomodoroTimer.Tick += (_, _) => PomodoroTick();
        UpdatePomodoroUi();
    }

    private static void StartTimer(TimeSpan interval, EventHandler tick)
    {
        var timer = new DispatcherTimer { Interval = interval };
        timer.Tick += tick;
        timer.Start();
    }

    private void UpdateClock()
    {
        var now = DateTime.Now;
        RolloverNotesIfNeeded(DateOnly.FromDateTime(now));

        TimeText.Text = now.ToString("HH:mm:ss");
        DateText.Text = now.ToString("M월 d일 (ddd)", new CultureInfo("ko-KR"));

        var minutes = now.Minute + now.Second / 60.0;
        SecondHandRotate.Angle = now.Second * 6;
        MinuteHandRotate.Angle = minutes * 6;
        HourHandRotate.Angle = (now.Hour % 12 + minutes / 60.0) * 30;

        if (_resetAtLocal is DateTime end)
            ResetText.Text = "⏳ " + FormatRemaining(end - now);

        if (_weeklyResetAtLocal is DateTime weeklyEnd)
            WeeklyResetText.Text = "⏳ " + FormatRemaining(weeklyEnd - now);
    }

    // 위젯이 자정을 넘겨 계속 떠 있으면 시계(DateText)는 오늘로 넘어가지만
    // 시작 시 한 번만 로드되는 _notes.Date는 그대로 남아 날짜가 어긋난다.
    // 매 틱마다 날짜를 비교해 바뀌었으면 오늘 것으로 새로 시작한다.
    private void RolloverNotesIfNeeded(DateOnly today)
    {
        if (_notes.Date == today) return;

        _notes.Date = today;
        _notes.Todos.Clear();
        _notes.Dones.Clear();
        _notes.Save();
    }

    // 주간 창은 남은 시간이 하루를 넘으므로 "일"까지 다룬다.
    private static string FormatRemaining(TimeSpan remain)
    {
        if (remain <= TimeSpan.Zero) return "재설정 대기 중";
        if (remain.TotalDays >= 1) return $"{(int)remain.TotalDays}일 {remain.Hours}시간 후 재설정";
        if (remain.TotalHours >= 1) return $"{(int)remain.TotalHours}시간 {remain.Minutes}분 후 재설정";
        return $"{remain.Minutes}분 후 재설정";
    }

    private async Task RefreshUsageAsync()
    {
        if (_usageRefreshing) return;
        _usageRefreshing = true;
        try
        {
            var usage = await _usageApiService.GetCurrentSessionUsageAsync();

            _lastUsage = usage;
            UsageCache.Save(usage);

            ApplyUsage(usage);
        }
        catch
        {
            // 조회에 실패하면 표시를 건드리지 않는다.
            // 마지막으로 성공한 값이 그대로 남아 있고, 리셋 카운트다운도 계속 흐른다.
            // 한 번도 성공한 적이 없을 때만 빈 상태를 보여준다.
            if (_lastUsage is null)
            {
                SetBar(UsageBarTrack, UsageBar, null);
                SetBar(WeeklyBarTrack, WeeklyBar, null);
                TokenText.Text = "🔥 -";
                WeeklyText.Text = "📊 -";
                _resetAtLocal = null;
                _weeklyResetAtLocal = null;
                ResetText.Text = "⏳ -";
                WeeklyResetText.Text = "⏳ -";
            }
        }
        finally
        {
            _usageRefreshing = false;
        }
    }

    private void ApplyUsage(ClaudeUsage usage)
    {
        SetBar(UsageBarTrack, UsageBar, usage.PercentUsed);
        TokenText.Text = $"🔥 {usage.PercentUsed:0.#}  % 사용됨";
        _resetAtLocal = usage.ResetsAtUtc.ToLocalTime();

        SetBar(WeeklyBarTrack, WeeklyBar, usage.WeeklyPercentUsed);
        WeeklyText.Text = usage.WeeklyPercentUsed is double weekly
            ? $"📊 {weekly:0.#}  % 사용됨"
            : "📊 -";
        _weeklyResetAtLocal = usage.WeeklyResetsAtUtc?.ToLocalTime();
        if (_weeklyResetAtLocal is null) WeeklyResetText.Text = "⏳ -";

        UpdateClock();
    }

    private static void SetBar(Grid track, Border bar, double? percent)
    {
        var width = track.ActualWidth;
        bar.Width = percent.HasValue && width > 0
            ? width * Math.Clamp(percent.Value, 0, 100) / 100.0
            : 0;
    }

    private async Task RefreshWeatherAsync()
    {
        try
        {
            var w = await _weatherService.GetWeatherAsync();
            WeatherText.Text = $"{w.Emoji} {w.TemperatureC:0.#}°  {w.Description} · {w.City}";
        }
        catch
        {
            WeatherText.Text = "🌡 날씨 조회 실패";
        }
    }

    private void NewsToggle_Click(object sender, MouseButtonEventArgs e)
    {
        _newsExpanded = !_newsExpanded;
        NewsPanel.Visibility = _newsExpanded ? Visibility.Visible : Visibility.Collapsed;
        NewsToggleText.Text = _newsExpanded ? "📰 뉴스  ▾" : "📰 뉴스  ▸";
        e.Handled = true;

        if (_newsExpanded && _newsPool.Count == 0)
            _ = RefreshNewsAsync();
    }

    private async Task RefreshNewsAsync()
    {
        if (_newsRefreshing) return;
        _newsRefreshing = true;
        NewsStatusText.Text = "불러오는 중…";
        try
        {
            _newsPool = await _newsService.GetNewsAsync(20);
            _newsShown = Math.Min(5, _newsPool.Count);
            RenderNewsList();
        }
        catch
        {
            // 조회 실패 시 이전 목록을 그대로 둔다. 한 번도 성공한 적이 없을 때만 실패 문구를 보여준다.
            NewsStatusText.Text = _newsPool.Count == 0 ? "뉴스를 불러오지 못했습니다" : "";
        }
        finally
        {
            _newsRefreshing = false;
        }
    }

    // "더보기"는 이미 받아 둔 목록 안에서 우선 더 보여주고, 바닥나면 그때 추가로 조회한다.
    private async void NewsMore_Click(object sender, RoutedEventArgs e)
    {
        if (_newsShown < _newsPool.Count)
        {
            _newsShown = Math.Min(_newsShown + 5, _newsPool.Count);
            RenderNewsList();
            return;
        }

        if (_newsRefreshing) return;
        _newsRefreshing = true;
        try
        {
            _newsPool = await _newsService.GetNewsAsync(_newsPool.Count + 20);
            _newsShown = Math.Min(_newsShown + 5, _newsPool.Count);
            RenderNewsList();
        }
        catch { /* 실패 시 기존 목록 유지 */ }
        finally { _newsRefreshing = false; }
    }

    private async void NewsRefresh_Click(object sender, RoutedEventArgs e) => await RefreshNewsAsync();

    private void RenderNewsList()
    {
        var now = DateTimeOffset.Now;
        NewsList.ItemsSource = _newsPool.Take(_newsShown)
            .Select(n => new NewsItemView(n.Title, $"{n.Source} · {FormatNewsAge(n.PublishedAt, now)}", n.Link))
            .ToList();

        // 새로고침을 눌러도 상위 헤드라인이 그대로일 때가 많아, 목록이 안 바뀐 걸 "새로고침이
        // 안 된다"고 오해하기 쉽다. 마지막으로 조회에 성공한 시각을 남겨 눈으로 확인할 수 있게 한다.
        NewsStatusText.Text = _newsPool.Count == 0
            ? "뉴스가 없습니다"
            : $"마지막 새로고침 {now:HH:mm:ss}";
    }

    private static string FormatNewsAge(DateTimeOffset? publishedAt, DateTimeOffset now)
    {
        if (publishedAt is not DateTimeOffset t) return "";
        var span = now - t;
        if (span.TotalMinutes < 1) return "방금";
        if (span.TotalHours < 1) return $"{(int)span.TotalMinutes}분 전";
        if (span.TotalDays < 1) return $"{(int)span.TotalHours}시간 전";
        return $"{(int)span.TotalDays}일 전";
    }

    private void NewsItem_Click(object sender, MouseButtonEventArgs e)
    {
        if (sender is not FrameworkElement { DataContext: NewsItemView item } || string.IsNullOrWhiteSpace(item.Link))
            return;

        try
        {
            Process.Start(new ProcessStartInfo(item.Link) { UseShellExecute = true });
        }
        catch { /* 브라우저 실행 실패는 무시 */ }
    }

    private void PomodoroTick()
    {
        _pomodoroRemaining -= TimeSpan.FromSeconds(1);
        if (_pomodoroRemaining <= TimeSpan.Zero)
            AdvancePomodoroPhase();
        UpdatePomodoroUi();
    }

    private void AdvancePomodoroPhase()
    {
        System.Media.SystemSounds.Asterisk.Play();

        if (_pomodoroPhase == PomodoroPhase.Work)
        {
            _completedWorkSessions++;
            _pomodoroPhase = _completedWorkSessions % SessionsBeforeLongBreak == 0
                ? PomodoroPhase.LongBreak
                : PomodoroPhase.ShortBreak;
        }
        else
        {
            _pomodoroPhase = PomodoroPhase.Work;
        }

        _pomodoroRemaining = DurationFor(_pomodoroPhase);
    }

    private TimeSpan DurationFor(PomodoroPhase phase) => phase switch
    {
        PomodoroPhase.ShortBreak => TimeSpan.FromMinutes(_pomodoroSettings.ShortBreakMinutes),
        PomodoroPhase.LongBreak => TimeSpan.FromMinutes(_pomodoroSettings.LongBreakMinutes),
        _ => TimeSpan.FromMinutes(_pomodoroSettings.WorkMinutes),
    };

    private void UpdatePomodoroUi()
    {
        PomodoroTimeText.Text = $"{(int)_pomodoroRemaining.TotalMinutes:00}:{_pomodoroRemaining.Seconds:00}";
        PomodoroStateText.Text = _pomodoroPhase switch
        {
            PomodoroPhase.ShortBreak => "☕ 휴식",
            PomodoroPhase.LongBreak => "🌙 긴 휴식",
            _ => $"🍅 집중 · 오늘 {_completedWorkSessions}회",
        };
        PomodoroToggleButton.Content = _pomodoroRunning ? "정지" : "시작";
    }

    private void PomodoroToggle_Click(object sender, RoutedEventArgs e)
    {
        if (_pomodoroRunning)
            _pomodoroTimer.Stop();
        else
            _pomodoroTimer.Start();

        _pomodoroRunning = !_pomodoroRunning;
        UpdatePomodoroUi();
    }

    private void PomodoroReset_Click(object sender, RoutedEventArgs e)
    {
        _pomodoroTimer.Stop();
        _pomodoroRunning = false;
        _pomodoroPhase = PomodoroPhase.Work;
        _completedWorkSessions = 0;
        _pomodoroRemaining = DurationFor(PomodoroPhase.Work);
        UpdatePomodoroUi();
    }

    private void PomodoroSettings_Click(object sender, RoutedEventArgs e)
    {
        var dialog = new SettingsWindow(_pomodoroSettings, _weatherSettings, _newsSettings) { Owner = this };
        if (dialog.ShowDialog() != true) return;

        _pomodoroSettings = dialog.Result;
        _pomodoroSettings.Save();

        _weatherSettings = dialog.WeatherResult;
        _weatherSettings.Save();
        _ = RefreshWeatherAsync();

        _newsSettings = dialog.NewsResult;
        _newsSettings.Save();
        // 검색어/자격 증명이 바뀌었을 수 있으니 목록을 비우고 펼쳐져 있으면 다시 조회한다.
        _newsPool = new List<NewsItem>();
        if (_newsExpanded) _ = RefreshNewsAsync();

        // 진행 중이 아니면 현재 표시를 새 설정으로 바로 갱신
        if (!_pomodoroRunning)
        {
            _pomodoroRemaining = DurationFor(_pomodoroPhase);
            UpdatePomodoroUi();
        }
    }

    private void StopDragPropagation(object sender, MouseButtonEventArgs e) => e.Handled = true;

    private void NotesToggle_Click(object sender, MouseButtonEventArgs e)
    {
        _notesExpanded = !_notesExpanded;
        NotesPanel.Visibility = _notesExpanded ? Visibility.Visible : Visibility.Collapsed;
        NotesToggleText.Text = _notesExpanded ? "📝 오늘 할 일 · 한 일  ▾" : "📝 오늘 할 일 · 한 일  ▸";
        e.Handled = true;
    }

    private void TodoInput_KeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter) AddTodo();
    }

    private void TodoAdd_Click(object sender, RoutedEventArgs e) => AddTodo();

    private void AddTodo()
    {
        var text = TodoInput.Text.Trim();
        if (text.Length == 0) return;
        _notes.Todos.Add(text);
        _notes.Save();
        TodoInput.Clear();
    }

    private void DoneInput_KeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter) AddDone();
    }

    private void DoneAdd_Click(object sender, RoutedEventArgs e) => AddDone();

    private void AddDone()
    {
        var text = DoneInput.Text.Trim();
        if (text.Length == 0) return;
        _notes.Dones.Add(text);
        _notes.Save();
        DoneInput.Clear();
    }

    private void TodoDelete_Click(object sender, RoutedEventArgs e)
    {
        if (sender is Button { DataContext: string item })
        {
            _notes.Todos.Remove(item);
            _notes.Save();
        }
    }

    private void DoneDelete_Click(object sender, RoutedEventArgs e)
    {
        if (sender is Button { DataContext: string item })
        {
            _notes.Dones.Remove(item);
            _notes.Save();
        }
    }

    private void ToggleClockStyle_Click(object sender, RoutedEventArgs e)
    {
        _showAnalogClock = !_showAnalogClock;
        TimeText.Visibility = _showAnalogClock ? Visibility.Collapsed : Visibility.Visible;
        AnalogClockCanvas.Visibility = _showAnalogClock ? Visibility.Visible : Visibility.Collapsed;
        ToggleClockMenuItem.Header = _showAnalogClock ? "디지털 시계로 전환" : "아날로그 시계로 전환";
    }

    private void Window_MouseLeftButtonDown(object sender, MouseButtonEventArgs e) => DragMove();

    private async void Refresh_Click(object sender, RoutedEventArgs e)
    {
        await RefreshUsageAsync();
        await RefreshWeatherAsync();
        if (_newsExpanded) await RefreshNewsAsync();
    }

    private void Exit_Click(object sender, RoutedEventArgs e) => Close();
}
