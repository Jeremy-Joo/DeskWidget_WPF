using System.Globalization;
using System.Windows;
using System.Windows.Input;
using System.Windows.Threading;
using DeskWidget.Services;

namespace DeskWidget;

public partial class MainWindow : Window
{
    private readonly ClaudeUsageApiService _usageApiService = new();
    private readonly WeatherService _weatherService = new();

    private DateTime? _resetAtLocal;   // 시계 틱에서 리셋 카운트다운 갱신용
    private bool _usageRefreshing;

    // 뽀모도로
    private const int SessionsBeforeLongBreak = 4;

    private PomodoroSettings _pomodoroSettings = PomodoroSettings.Load();
    private readonly DispatcherTimer _pomodoroTimer = new() { Interval = TimeSpan.FromSeconds(1) };
    private PomodoroPhase _pomodoroPhase = PomodoroPhase.Work;
    private TimeSpan _pomodoroRemaining;
    private int _completedWorkSessions;
    private bool _pomodoroRunning;

    private enum PomodoroPhase { Work, ShortBreak, LongBreak }

    public MainWindow()
    {
        InitializeComponent();
        Loaded += MainWindow_Loaded;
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
        TimeText.Text = now.ToString("HH:mm:ss");
        DateText.Text = now.ToString("M월 d일 (ddd)", new CultureInfo("ko-KR"));

        if (_resetAtLocal is DateTime end)
        {
            var remain = end - now;
            ResetText.Text = remain > TimeSpan.Zero
                ? $"⏳ {(int)remain.TotalHours}시간 {remain.Minutes}분 후 재설정"
                : "⏳ 재설정 대기 중";
        }
    }

    private async Task RefreshUsageAsync()
    {
        if (_usageRefreshing) return;
        _usageRefreshing = true;
        try
        {
            var usage = await _usageApiService.GetCurrentSessionUsageAsync();

            SetUsageBar(usage.PercentUsed);
            TokenText.Text = $"🔥 {usage.PercentUsed:0.#}% 사용됨";
            _resetAtLocal = usage.ResetsAtUtc.ToLocalTime();
            UpdateClock();
        }
        catch
        {
            SetUsageBar(null);
            TokenText.Text = "🔥 사용량 조회 실패";
            _resetAtLocal = null;
            ResetText.Text = "⏳ -";
        }
        finally
        {
            _usageRefreshing = false;
        }
    }

    private void SetUsageBar(double? percent)
    {
        var track = UsageBarTrack.ActualWidth;
        UsageBar.Width = percent.HasValue && track > 0
            ? track * Math.Clamp(percent.Value, 0, 100) / 100.0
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
        var dialog = new SettingsWindow(_pomodoroSettings) { Owner = this };
        if (dialog.ShowDialog() != true) return;

        _pomodoroSettings = dialog.Result;
        _pomodoroSettings.Save();

        // 진행 중이 아니면 현재 표시를 새 설정으로 바로 갱신
        if (!_pomodoroRunning)
        {
            _pomodoroRemaining = DurationFor(_pomodoroPhase);
            UpdatePomodoroUi();
        }
    }

    private void Window_MouseLeftButtonDown(object sender, MouseButtonEventArgs e) => DragMove();

    private async void Refresh_Click(object sender, RoutedEventArgs e)
    {
        await RefreshUsageAsync();
        await RefreshWeatherAsync();
    }

    private void Exit_Click(object sender, RoutedEventArgs e) => Close();
}
