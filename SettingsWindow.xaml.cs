using System.Windows;
using System.Windows.Controls;
using DeskWidget.Services;

namespace DeskWidget;

public partial class SettingsWindow : Window
{
    public PomodoroSettings Result { get; private set; }
    public WeatherSettings WeatherResult { get; private set; }
    public WidgetSettings WidgetResult { get; private set; }
    public NewsSettings NewsResult { get; private set; }

    private readonly LocationSearchService _locationSearch = new();
    private double? _selectedLat;
    private double? _selectedLon;
    private bool _settingCityTextProgrammatically;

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
        _selectedLat = currentWeather.ManualLatitude;
        _selectedLon = currentWeather.ManualLongitude;
        // 검색으로 고른 뒤가 아니라 사용자가 직접 글자를 고치면, 그 전에 골랐던 좌표는 더 이상 안 맞으니 버린다.
        WeatherCityBox.TextChanged += (_, _) =>
        {
            if (_settingCityTextProgrammatically) return;
            _selectedLat = null;
            _selectedLon = null;
        };
        NewsTopicBox.Text = currentNews.Topic ?? "";
        NewsGridTopicsBox.Text = string.Join(", ", currentNews.GridTopics);
        NaverClientIdBox.Text = currentNews.NaverClientId ?? "";
        NaverClientSecretBox.Text = currentNews.NaverClientSecret ?? "";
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
            ManualLatitude = _selectedLat,
            ManualLongitude = _selectedLon,
        };
        NewsResult = new NewsSettings
        {
            Topic = string.IsNullOrWhiteSpace(NewsTopicBox.Text) ? null : NewsTopicBox.Text.Trim(),
            GridTopics = NewsGridTopicsBox.Text.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
                .Take(10)
                .ToList(),
            NaverClientId = string.IsNullOrWhiteSpace(NaverClientIdBox.Text) ? null : NaverClientIdBox.Text.Trim(),
            NaverClientSecret = string.IsNullOrWhiteSpace(NaverClientSecretBox.Text) ? null : NaverClientSecretBox.Text.Trim(),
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

    private async void WeatherSearch_Click(object sender, RoutedEventArgs e)
    {
        var query = WeatherCityBox.Text.Trim();
        if (string.IsNullOrWhiteSpace(query)) return;

        WeatherSearchButton.IsEnabled = false;
        try
        {
            var results = await _locationSearch.SearchAsync(query);
            WeatherResultsBox.DisplayMemberPath = nameof(LocationResult.DisplayName);
            WeatherResultsBox.ItemsSource = results;
            WeatherResultsBox.Visibility = results.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
            if (results.Count == 0)
                MessageBox.Show(this, "검색 결과가 없습니다.", "날씨 위치 검색", MessageBoxButton.OK, MessageBoxImage.Information);
        }
        catch
        {
            MessageBox.Show(this, "검색에 실패했습니다. 잠시 후 다시 시도해 주세요.", "날씨 위치 검색", MessageBoxButton.OK, MessageBoxImage.Warning);
        }
        finally
        {
            WeatherSearchButton.IsEnabled = true;
        }
    }

    private void WeatherResultsBox_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (WeatherResultsBox.SelectedItem is not LocationResult picked) return;

        _settingCityTextProgrammatically = true;
        WeatherCityBox.Text = picked.ShortName;
        _settingCityTextProgrammatically = false;

        _selectedLat = picked.Latitude;
        _selectedLon = picked.Longitude;
        WeatherResultsBox.Visibility = Visibility.Collapsed;
    }

    // 1~180분 범위의 정수만 허용, 그 밖이면 기존값 유지
    private static int Parse(string text, int fallback)
        => int.TryParse(text, out var v) && v is >= 1 and <= 180 ? v : fallback;
}
