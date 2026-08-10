using System.Windows;
using DeskWidget.Services;

namespace DeskWidget;

public partial class SettingsWindow : Window
{
    public PomodoroSettings Result { get; private set; }
    public WidgetSettings WidgetResult { get; private set; }

    public SettingsWindow(PomodoroSettings current, WidgetSettings widget)
    {
        InitializeComponent();
        Result = current;
        WidgetResult = widget;

        WorkBox.Text = current.WorkMinutes.ToString();
        ShortBox.Text = current.ShortBreakMinutes.ToString();
        LongBox.Text = current.LongBreakMinutes.ToString();

        ShowUsageBox.IsChecked = widget.ShowUsage;
        ShowWeeklyBox.IsChecked = widget.ShowWeekly;
        ShowFableBox.IsChecked = widget.ShowFable;
        ShowPomodoroBox.IsChecked = widget.ShowPomodoro;
    }

    private void Save_Click(object sender, RoutedEventArgs e)
    {
        Result = new PomodoroSettings
        {
            WorkMinutes = Parse(WorkBox.Text, Result.WorkMinutes),
            ShortBreakMinutes = Parse(ShortBox.Text, Result.ShortBreakMinutes),
            LongBreakMinutes = Parse(LongBox.Text, Result.LongBreakMinutes),
        };
        WidgetResult = new WidgetSettings
        {
            ShowUsage = ShowUsageBox.IsChecked == true,
            ShowWeekly = ShowWeeklyBox.IsChecked == true,
            ShowFable = ShowFableBox.IsChecked == true,
            ShowPomodoro = ShowPomodoroBox.IsChecked == true,
        };
        DialogResult = true;
    }

    private void Cancel_Click(object sender, RoutedEventArgs e) => DialogResult = false;

    // 1~180분 범위의 정수만 허용, 그 밖이면 기존값 유지
    private static int Parse(string text, int fallback)
        => int.TryParse(text, out var v) && v is >= 1 and <= 180 ? v : fallback;
}
