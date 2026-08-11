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
    private WidgetSettings _widgetSettings = WidgetSettings.Load();
    private readonly NewsService _newsService = new();
    private NewsSettings _newsSettings = NewsSettings.Load();
    private bool _newsExpanded;
    private NewsGridWindow? _newsGridWindow;

    private DateTime? _resetAtLocal;         // 시계 틱에서 리셋 카운트다운 갱신용
    private DateTime? _weeklyResetAtLocal;
    private DateTime? _fableResetAtLocal;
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

        ApplyWidgetSettings();
        ApplyNewsSettings();

        UpdateClock();
        StartTimer(TimeSpan.FromSeconds(1), (_, _) => UpdateClock());
        StartTimer(TimeSpan.FromMinutes(1), async (_, _) => await RefreshUsageAsync());
        StartTimer(TimeSpan.FromMinutes(30), async (_, _) => await RefreshWeatherAsync());
        StartTimer(TimeSpan.FromMinutes(30), async (_, _) => await RefreshNewsAsync());

        // 첫 조회 전에 지난 실행에서 저장해 둔 값을 먼저 띄운다.
        // 앱을 켜자마자 조회가 실패해도 빈 값이 아니라 직전 값이 보이게 하려는 것.
        if (UsageCache.Load() is UsageCache cached)
        {
            _lastUsage = cached.ToUsage();
            ApplyUsage(_lastUsage);
        }

        _ = RefreshUsageAsync();
        _ = RefreshWeatherAsync();
        _ = RefreshNewsAsync();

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
        {
            if (_widgetSettings.CompactUsage)
            {
                ResetText.Text = BuildCompactResetLine(now);
            }
            else
            {
                ResetText.Text = "⏳ " + FormatRemaining(end - now);
                if (_weeklyResetAtLocal is DateTime weeklyEnd)
                    WeeklyResetText.Text = "⏳ " + FormatRemaining(weeklyEnd - now);
                if (_fableResetAtLocal is DateTime fableEnd)
                    FableResetText.Text = "⏳ " + FormatRemaining(fableEnd - now);
            }
        }
    }

    // 간결 모드에서 세션/주간/Fable 재설정 카운트다운을 한 줄로 합친다 (켜진 항목만).
    private string BuildCompactResetLine(DateTime now)
    {
        var segments = new List<string>();
        if (_resetAtLocal is DateTime sessionEnd) segments.Add(FormatRemaining(sessionEnd - now));
        if (_widgetSettings.ShowWeekly)
            segments.Add(_weeklyResetAtLocal is DateTime weeklyEnd ? FormatRemaining(weeklyEnd - now) : "-");
        if (_widgetSettings.ShowFable)
            segments.Add(_fableResetAtLocal is DateTime fableEnd ? FormatRemaining(fableEnd - now) : "-");
        return "⏳ " + string.Join(" / ", segments);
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

    private void ApplyWidgetSettings()
    {
        PomodoroPanel.Visibility = _widgetSettings.ShowPomodoro ? Visibility.Visible : Visibility.Collapsed;
        UsagePanel.Visibility = _widgetSettings.ShowUsage ? Visibility.Visible : Visibility.Collapsed;

        SessionLabelText.Visibility = _widgetSettings.CompactUsage ? Visibility.Collapsed : Visibility.Visible;
        WeeklyUsagePanel.Visibility = _widgetSettings.ShowWeekly && !_widgetSettings.CompactUsage
            ? Visibility.Visible : Visibility.Collapsed;
        FableUsagePanel.Visibility = _widgetSettings.ShowFable && !_widgetSettings.CompactUsage
            ? Visibility.Visible : Visibility.Collapsed;

        // 숨겨졌다 다시 보이면 레이아웃이 끝나야 바 트랙 폭이 잡히므로 한 박자 늦춰 다시 그린다.
        Dispatcher.BeginInvoke(DispatcherPriority.Loaded, new Action(() =>
        {
            if (_lastUsage is not null) ApplyUsage(_lastUsage);
        }));
    }

    // 주간 창은 남은 시간이 하루를 넘으므로 "일"까지 다룬다.
    private string FormatRemaining(TimeSpan remain)
    {
        if (remain <= TimeSpan.Zero) return _widgetSettings.CompactUsage ? "-" : "재설정 대기 중";

        if (_widgetSettings.CompactUsage)
        {
            if (remain.TotalDays >= 1) return $"{(int)remain.TotalDays}d {remain.Hours}h";
            if (remain.TotalHours >= 1) return $"{(int)remain.TotalHours}h {remain.Minutes}m";
            return $"{remain.Minutes}m";
        }

        if (remain.TotalDays >= 1) return $"{(int)remain.TotalDays}일 {remain.Hours}시간 후 재설정";
        if (remain.TotalHours >= 1) return $"{(int)remain.TotalHours}시간 {remain.Minutes}분 후 재설정";
        return $"{remain.Minutes}분 후 재설정";
    }

    private async Task RefreshUsageAsync()
    {
        if (_usageRefreshing || !_widgetSettings.ShowUsage) return;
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
                SetBar(FableBarTrack, FableBar, null);
                TokenText.Text = "🔥 -";
                WeeklyText.Text = "📊 -";
                FableText.Text = "✨ -";
                _resetAtLocal = null;
                _weeklyResetAtLocal = null;
                _fableResetAtLocal = null;
                ResetText.Text = "⏳ -";
                WeeklyResetText.Text = "⏳ -";
                FableResetText.Text = "⏳ -";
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
        SetBar(WeeklyBarTrack, WeeklyBar, usage.WeeklyPercentUsed);
        SetBar(FableBarTrack, FableBar, usage.FablePercentUsed);
        _resetAtLocal = usage.ResetsAtUtc.ToLocalTime();
        _weeklyResetAtLocal = usage.WeeklyResetsAtUtc?.ToLocalTime();
        _fableResetAtLocal = usage.FableResetsAtUtc?.ToLocalTime();

        if (_widgetSettings.CompactUsage)
        {
            TokenText.Text = BuildCompactPercentLine(usage);
        }
        else
        {
            TokenText.Text = $"🔥 {usage.PercentUsed:0.#}  % 사용됨";
            WeeklyText.Text = usage.WeeklyPercentUsed is double weekly
                ? $"📊 {weekly:0.#}  % 사용됨"
                : "📊 -";
            if (_weeklyResetAtLocal is null) WeeklyResetText.Text = "⏳ -";

            FableText.Text = usage.FablePercentUsed is double fable
                ? $"✨ {fable:0.#}  % 사용됨"
                : "✨ -";
            if (_fableResetAtLocal is null) FableResetText.Text = "⏳ -";
        }

        UpdateClock();
    }

    // 간결 모드에서 세션/주간/Fable 사용률을 한 줄로 합친다 (켜진 항목만).
    private string BuildCompactPercentLine(ClaudeUsage usage)
    {
        var segments = new List<string> { $"{usage.PercentUsed:0.#}  %" };
        if (_widgetSettings.ShowWeekly)
            segments.Add(usage.WeeklyPercentUsed is double weekly ? $"{weekly:0.#}  %" : "-");
        if (_widgetSettings.ShowFable)
            segments.Add(usage.FablePercentUsed is double fable ? $"{fable:0.#}  %" : "-");
        return string.Join("   /   ", segments);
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

            var parts = new List<string> { w.Emoji };
            if (_widgetSettings.ShowWeatherTemperature) parts.Add($"{w.TemperatureC:0.#}°");
            parts.Add(w.Description);
            if (_widgetSettings.ShowWeatherLocation) parts.Add($"· {w.City}");
            WeatherText.Text = string.Join(" ", parts);
        }
        catch
        {
            WeatherText.Text = "🌡 날씨 조회 실패";
        }
    }

    // 뉴스 주제가 비어 있으면 패널 자체를 숨기고 조회도 하지 않는다 (기본 주제로 대신 채우지 않는다).
    private void ApplyNewsSettings()
    {
        NewsSection.Visibility = string.IsNullOrWhiteSpace(_newsSettings.Topic)
            ? Visibility.Collapsed : Visibility.Visible;
        UpdateNewsToggleText();
    }

    private async Task RefreshNewsAsync()
    {
        if (string.IsNullOrWhiteSpace(_newsSettings.Topic)) return;
        try
        {
            var items = await _newsService.GetNewsAsync();
            NewsList.ItemsSource = items;

            // 상위 헤드라인은 몇 분 안에는 잘 안 바뀌는 경우가 많아, 새로고침을 눌러도 목록이
            // 그대로면 "새로고침이 안 된다"고 오해하기 쉽다. 조회 성공 시각을 남겨 조회 자체는
            // 됐다는 걸 눈으로 확인할 수 있게 한다.
            NewsStatusText.Text = items.Count == 0 ? "뉴스가 없습니다" : $"마지막 새로고침 {DateTime.Now:HH:mm:ss}";
        }
        catch
        {
            // 조회 실패 시 마지막으로 성공한 뉴스 목록을 그대로 둔다.
        }
    }

    private void NewsToggle_Click(object sender, MouseButtonEventArgs e)
    {
        _newsExpanded = !_newsExpanded;
        NewsPanel.Visibility = _newsExpanded ? Visibility.Visible : Visibility.Collapsed;
        UpdateNewsToggleText();
        e.Handled = true;
    }

    private async void NewsRefresh_Click(object sender, MouseButtonEventArgs e)
    {
        e.Handled = true;
        await RefreshNewsAsync();
    }

    // X 버튼/Esc로 그리드를 닫았을 수도 있으니 메뉴를 열 때마다 실제 상태로 라벨을 맞춘다.
    private void ContextMenu_Opened(object sender, RoutedEventArgs e)
    {
        NewsGridMenuItem.Header = _newsGridWindow is { IsVisible: true } ? "뉴스 그리드 끄기" : "뉴스 그리드 보기";
    }

    // 메뉴를 다시 클릭하면 켜져 있던 그리드는 끄고, 꺼져 있으면 켠다 (켤 때 칸 비율은 유지됨).
    private void NewsGrid_Click(object sender, RoutedEventArgs e)
    {
        if (_newsGridWindow is { IsVisible: true })
        {
            _newsGridWindow.Hide();
            NewsGridMenuItem.Header = "뉴스 그리드 보기";
            return;
        }

        if (_newsGridWindow is { IsLoaded: true })
        {
            _newsGridWindow.Show();
            _newsGridWindow.Activate();
            NewsGridMenuItem.Header = "뉴스 그리드 끄기";
            return;
        }

        if (_newsSettings.GridTopics.Count == 0)
        {
            MessageBox.Show(this, "설정에서 뉴스 그리드 주제를 먼저 등록해 주세요.", "뉴스 그리드",
                MessageBoxButton.OK, MessageBoxImage.Information);
            return;
        }

        _newsGridWindow = new NewsGridWindow(_newsSettings, this);
        _newsGridWindow.Closed += (_, _) => { _newsGridWindow = null; NewsGridMenuItem.Header = "뉴스 그리드 보기"; };
        _newsGridWindow.Show();
        NewsGridMenuItem.Header = "뉴스 그리드 끄기";
    }

    private void UpdateNewsToggleText()
    {
        NewsToggleText.Text = $"📰 {_newsSettings.Topic} 뉴스  {(_newsExpanded ? "▾" : "▸")}";
    }

    private void NewsItem_Click(object sender, MouseButtonEventArgs e)
    {
        if (sender is FrameworkElement { Tag: string url } && !string.IsNullOrWhiteSpace(url))
            Process.Start(new ProcessStartInfo(url) { UseShellExecute = true });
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
        var dialog = new SettingsWindow(_pomodoroSettings, _weatherSettings, _widgetSettings, _newsSettings) { Owner = this };
        if (dialog.ShowDialog() != true) return;

        _pomodoroSettings = dialog.Result;
        _pomodoroSettings.Save();

        _weatherSettings = dialog.WeatherResult;
        _weatherSettings.Save();
        _ = RefreshWeatherAsync();

        _newsSettings = dialog.NewsResult;
        _newsSettings.Save();
        ApplyNewsSettings();
        _ = RefreshNewsAsync();

        var usageWasOff = !_widgetSettings.ShowUsage;
        _widgetSettings = dialog.WidgetResult;
        _widgetSettings.Save();
        ApplyWidgetSettings();

        // 꺼져 있는 동안은 조회를 멈췄으므로, 다시 켜지면 즉시 한 번 갱신한다.
        if (usageWasOff && _widgetSettings.ShowUsage)
            _ = RefreshUsageAsync();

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
        await RefreshNewsAsync();
    }

    private void Exit_Click(object sender, RoutedEventArgs e) => Close();
}
