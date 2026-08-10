using System.Net.Http;
using System.Xml.Linq;

namespace DeskWidget.Services;

public record NewsItem(string Title, string Link, string? Source);

/// <summary>
/// Google News RSS(무료, 인증 불필요)에서 뉴스를 검색해 가져온다. 검색어는
/// NewsSettings.Topic이 설정돼 있으면 그것을, 없으면 AI·산업용 로봇 기본 검색어를 쓴다.
/// </summary>
public class NewsService
{
    private const string DefaultQuery = "AI OR 인공지능 OR \"산업용 로봇\" OR 로봇공학";
    private const int DefaultCount = 5;

    private static readonly HttpClient Http = new() { Timeout = TimeSpan.FromSeconds(10) };

    public async Task<List<NewsItem>> GetNewsAsync()
    {
        var topic = NewsSettings.Load().Topic;
        var query = string.IsNullOrWhiteSpace(topic) ? DefaultQuery : topic;

        var url = "https://news.google.com/rss/search?q=" + Uri.EscapeDataString(query) + "&hl=ko&gl=KR&ceid=KR:ko";
        var xml = await Http.GetStringAsync(url);
        var doc = XDocument.Parse(xml);

        return doc.Descendants("item")
            .Take(DefaultCount)
            .Select(ToNewsItem)
            .ToList();
    }

    private static NewsItem ToNewsItem(XElement item)
    {
        var rawTitle = item.Element("title")?.Value ?? "";
        var link = item.Element("link")?.Value ?? "";

        // Google News 제목은 보통 "헤드라인 - 언론사" 형태라 언론사명을 분리해 낸다.
        var idx = rawTitle.LastIndexOf(" - ", StringComparison.Ordinal);
        var title = idx > 0 ? rawTitle[..idx] : rawTitle;
        var source = idx > 0 ? rawTitle[(idx + 3)..] : null;

        return new NewsItem(title, link, source);
    }
}
