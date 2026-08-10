using System.IO;
using System.Text.Json;

namespace DeskWidget.Services;

/// <summary>
/// 뉴스 피드 검색 주제를 수동으로 지정하기 위한 설정. 비워두면 기본값(AI·산업용 로봇)으로 동작한다.
/// </summary>
public class NewsSettings
{
    public string? Topic { get; set; }

    private static string FilePath
    {
        get
        {
            var dir = Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
                "DeskWidget");
            Directory.CreateDirectory(dir);
            return Path.Combine(dir, "news_settings.json");
        }
    }

    public static NewsSettings Load()
    {
        try
        {
            if (File.Exists(FilePath))
                return JsonSerializer.Deserialize<NewsSettings>(File.ReadAllText(FilePath)) ?? new();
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
