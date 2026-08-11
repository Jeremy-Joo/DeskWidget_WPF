using System.IO;
using System.Text.Json;

namespace DeskWidget.Services;

/// <summary>
/// 뉴스 피드 검색 주제와 네이버 뉴스 검색 API 자격 증명(선택)을 담는다. Topic이 비어 있으면
/// 뉴스 패널 자체를 표시하지 않는다. 네이버 Client ID/Secret이 비어 있으면 구글 뉴스만 쓴다.
/// 발급: https://developers.naver.com/apps (검색 API 사용 신청)
/// </summary>
public class NewsSettings
{
    public string? Topic { get; set; }

    // 뉴스 그리드 모드(전체화면)에서 열별로 보여줄 주제 목록. 최대 10개.
    public List<string> GridTopics { get; set; } = [];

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
