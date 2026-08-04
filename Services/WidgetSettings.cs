using System.IO;
using System.Text.Json;

namespace DeskWidget.Services;

/// <summary>
/// 위젯 표시 항목 설정. ShowUsage가 꺼지면 사용량 섹션 전체(세션·주간·Fable)를 숨긴다.
/// </summary>
public class WidgetSettings
{
    public bool ShowUsage { get; set; } = true;
    public bool ShowWeekly { get; set; } = true;
    public bool ShowFable { get; set; } = true;
    public bool ShowPomodoro { get; set; } = true;

    private static string FilePath
    {
        get
        {
            var dir = Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
                "DeskWidget");
            Directory.CreateDirectory(dir);
            return Path.Combine(dir, "widget.json");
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
