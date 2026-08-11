using System.IO;
using System.Text.Json;

namespace DeskWidget.Services;

/// <summary>
/// 위젯 화면 표시 옵션. 뽀모도로 패널·클로드 사용량 패널(세션/주간/Fable) 표시 여부,
/// 사용량/재설정 시간 간결 표시 여부, 날씨의 온도·지역명 표시 여부를 담는다.
/// </summary>
public class WidgetSettings
{
    public bool ShowPomodoro { get; set; } = true;
    public bool ShowUsage { get; set; } = true;
    public bool ShowWeekly { get; set; } = true;
    public bool ShowFable { get; set; } = true;
    public bool CompactUsage { get; set; } = false;
    public bool ShowWeatherTemperature { get; set; } = true;
    public bool ShowWeatherLocation { get; set; } = true;

    private static string FilePath
    {
        get
        {
            var dir = Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
                "DeskWidget");
            Directory.CreateDirectory(dir);
            return Path.Combine(dir, "widget_settings.json");
        }
    }

    public static WidgetSettings Load()
    {
        try
        {
            if (File.Exists(FilePath))
                return JsonSerializer.Deserialize<WidgetSettings>(File.ReadAllText(FilePath)) ?? new();
        }
        catch { /* 손상 시 기본값 */ }
        return new();
    }

    public void Save()
    {
        try
        {
            File.WriteAllText(FilePath, JsonSerializer.Serialize(this));
        }
        catch { /* 저장 실패는 무시 */ }
    }
}
