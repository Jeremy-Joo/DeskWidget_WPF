using System.Net.Http;
using System.Xml.Linq;

namespace DeskWidget.Services;

public record NewsItem(string Title, string Link, string? Source);

/// <summary>
/// Google News RSS(무료, 인증 불필요)에서 뉴스를 검색해 가져온다. 검색어는
/// NewsSettings.Topic 그대로 쓰며, 주제가 없으면 아무것도 가져오지 않는다
/// (뉴스 패널 자체를 표시하지 않는 게 호출 쪽 책임이다).
/// </summary>
public class NewsService
{
    private const int DefaultCount = 5;

    private static readonly HttpClient Http = new() { Timeout = TimeSpan.FromSeconds(10) };

    public async Task<List<NewsItem>> GetNewsAsync()
    {
        var topic = NewsSettings.Load().Topic;
        if (string.IsNullOrWhiteSpace(topic)) return [];

        var url = "https://news.google.com/rss/search?q=" + Uri.EscapeDataString(topic) + "&hl=ko&gl=KR&ceid=KR:ko";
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
