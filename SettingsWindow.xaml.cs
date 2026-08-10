using System.Windows;
using DeskWidget.Services;

namespace DeskWidget;

public partial class SettingsWindow : Window
{
    public PomodoroSettings Result { get; private set; }
    public WeatherSettings WeatherResult { get; private set; }
    public WidgetSettings WidgetResult { get; private set; }
    public NewsSettings NewsResult { get; private set; }

    public SettingsWindow(PomodoroSettings current, WeatherSettings currentWeather, WidgetSettings currentWidget, NewsSettings currentNews)
    {
        InitializeComponent();
        Result = current;
        WeatherResult = currentWeather;
        WidgetResult = currentWidget;
        NewsResult = currentNews;
        WorkBox.Text = current.WorkMinutes.ToString();
        ShortBox.Text = current.ShortBreakMinutes.ToString();
        LongBox.Text = current.LongBreakMinutes.ToString();
        WeatherCityBox.Text = currentWeather.ManualCity ?? "";
        NewsTopicBox.Text = currentNews.Topic ?? "";
        ShowPomodoroBox.IsChecked = currentWidget.ShowPomodoro;
        ShowTemperatureBox.IsChecked = currentWidget.ShowWeatherTemperature;
        ShowLocationBox.IsChecked = currentWidget.ShowWeatherLocation;
        ShowUsageBox.IsChecked = currentWidget.ShowUsage;
        ShowWeeklyBox.IsChecked = currentWidget.ShowWeekly;
        ShowFableBox.IsChecked = currentWidget.ShowFable;
        CompactUsageBox.IsChecked = currentWidget.CompactUsage;
    }

    private void Save_Click(object sender, RoutedEventArgs e)
    {
        Result = new PomodoroSettings
        {
            WorkMinutes = Parse(WorkBox.Text, Result.WorkMinutes),
            ShortBreakMinutes = Parse(ShortBox.Text, Result.ShortBreakMinutes),
            LongBreakMinutes = Parse(LongBox.Text, Result.LongBreakMinutes),
        };
        WeatherResult = new WeatherSettings
        {
            ManualCity = string.IsNullOrWhiteSpace(WeatherCityBox.Text) ? null : WeatherCityBox.Text.Trim(),
        };
        NewsResult = new NewsSettings
        {
            Topic = string.IsNullOrWhiteSpace(NewsTopicBox.Text) ? null : NewsTopicBox.Text.Trim(),
        };
        WidgetResult = new WidgetSettings
        {
            ShowPomodoro = ShowPomodoroBox.IsChecked ?? true,
            ShowWeatherTemperature = ShowTemperatureBox.IsChecked ?? true,
            ShowWeatherLocation = ShowLocationBox.IsChecked ?? true,
            ShowUsage = ShowUsageBox.IsChecked ?? true,
            ShowWeekly = ShowWeeklyBox.IsChecked ?? true,
            ShowFable = ShowFableBox.IsChecked ?? true,
            CompactUsage = CompactUsageBox.IsChecked ?? false,
        };
        DialogResult = true;
    }

    private void Cancel_Click(object sender, RoutedEventArgs e) => DialogResult = false;

    // 1~180분 범위의 정수만 허용, 그 밖이면 기존값 유지
    private static int Parse(string text, int fallback)
        => int.TryParse(text, out var v) && v is >= 1 and <= 180 ? v : fallback;
}
