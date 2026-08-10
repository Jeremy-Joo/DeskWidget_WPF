using System.IO;
using System.Text.Json;

namespace DeskWidget.Services;

/// <summary>
/// 뉴스 검색어와 네이버 뉴스 검색 API 자격 증명(선택). 구글 뉴스는 키 없이 항상 조회되고,
/// 네이버 Client ID/Secret이 비어 있으면 네이버 뉴스는 건너뛴다.
/// 발급: https://developers.naver.com/apps (검색 API 사용 신청)
/// </summary>
public class NewsSettings
{
    public string? Keyword { get; set; }
    public string? NaverClientId { get; set; }
    public string? NaverClientSecret { get; set; }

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
