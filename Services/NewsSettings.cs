using System.IO;
using System.Text.Json;

namespace DeskWidget.Services;

/// <summary>
/// 뉴스 피드 검색 주제를 수동으로 지정하기 위한 설정. 비워두면 뉴스 패널 자체를 표시하지 않는다.
/// </summary>
public class NewsSettings
{
    public string? Topic { get; set; }

    // 뉴스 그리드 모드(전체화면)에서 열별로 보여줄 주제 목록. 최대 10개.
    public List<string> GridTopics { get; set; } = [];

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
