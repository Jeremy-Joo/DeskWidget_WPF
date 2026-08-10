using System.Windows;
using DeskWidget.Services;

namespace DeskWidget;

public partial class SettingsWindow : Window
{
    public PomodoroSettings Result { get; private set; }
    public WeatherSettings WeatherResult { get; private set; }
    public NewsSettings NewsResult { get; private set; }

    public SettingsWindow(PomodoroSettings current, WeatherSettings currentWeather, NewsSettings currentNews)
    {
        InitializeComponent();
        Result = current;
        WeatherResult = currentWeather;
        NewsResult = currentNews;
        WorkBox.Text = current.WorkMinutes.ToString();
        ShortBox.Text = current.ShortBreakMinutes.ToString();
        LongBox.Text = current.LongBreakMinutes.ToString();
        WeatherCityBox.Text = currentWeather.ManualCity ?? "";
        NewsKeywordBox.Text = currentNews.Keyword ?? "";
        NaverClientIdBox.Text = currentNews.NaverClientId ?? "";
        NaverClientSecretBox.Text = currentNews.NaverClientSecret ?? "";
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
            Keyword = string.IsNullOrWhiteSpace(NewsKeywordBox.Text) ? null : NewsKeywordBox.Text.Trim(),
            NaverClientId = string.IsNullOrWhiteSpace(NaverClientIdBox.Text) ? null : NaverClientIdBox.Text.Trim(),
            NaverClientSecret = string.IsNullOrWhiteSpace(NaverClientSecretBox.Text) ? null : NaverClientSecretBox.Text.Trim(),
        };
        DialogResult = true;
    }

    private void Cancel_Click(object sender, RoutedEventArgs e) => DialogResult = false;

    // 1~180분 범위의 정수만 허용, 그 밖이면 기존값 유지
    private static int Parse(string text, int fallback)
        => int.TryParse(text, out var v) && v is >= 1 and <= 180 ? v : fallback;
}
