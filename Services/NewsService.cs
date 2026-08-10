using System.Net;
using System.Net.Http;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Xml.Linq;

namespace DeskWidget.Services;

public record NewsItem(string Title, string Link, string Source, DateTimeOffset? PublishedAt);

/// <summary>
/// 구글 뉴스 RSS(키 불필요)와 네이버 뉴스 검색 API(선택, Client ID/Secret 필요)를 함께 조회해
/// 최신순으로 합친다. 네이버 자격 증명이 없으면 구글 뉴스만 반환한다.
/// 둘 중 하나가 실패해도 나머지 결과는 그대로 보여준다.
/// </summary>
public class NewsService
{
    private static readonly HttpClient Http = new() { Timeout = TimeSpan.FromSeconds(10) };
    private static readonly Regex HtmlTagPattern = new("<.*?>", RegexOptions.Compiled);

    public async Task<List<NewsItem>> GetNewsAsync(int count = 20)
    {
        var settings = NewsSettings.Load();

        var googleTask = SafeAsync(GetGoogleNewsAsync(settings.Keyword, count));
        var naverTask = string.IsNullOrWhiteSpace(settings.NaverClientId) || string.IsNullOrWhiteSpace(settings.NaverClientSecret)
            ? Task.FromResult(new List<NewsItem>())
            : SafeAsync(GetNaverNewsAsync(settings.Keyword, settings.NaverClientId, settings.NaverClientSecret, count));

        var results = await Task.WhenAll(googleTask, naverTask);

        return results
            .SelectMany(list => list)
            .GroupBy(n => n.Title.Trim().ToLowerInvariant())
            .Select(g => g.First())
            .OrderByDescending(n => n.PublishedAt ?? DateTimeOffset.MinValue)
            .Take(count)
            .ToList();
    }

    private static async Task<List<NewsItem>> SafeAsync(Task<List<NewsItem>> task)
    {
        try { return await task; }
        catch { return new List<NewsItem>(); }
    }

    private static async Task<List<NewsItem>> GetGoogleNewsAsync(string? keyword, int count)
    {
        var url = string.IsNullOrWhiteSpace(keyword)
            ? "https://news.google.com/rss?hl=ko&gl=KR&ceid=KR:ko"
            : $"https://news.google.com/rss/search?q={Uri.EscapeDataString(keyword)}&hl=ko&gl=KR&ceid=KR:ko";

        var xml = await Http.GetStringAsync(url);
        var doc = XDocument.Parse(xml);

        return doc.Descendants("item").Take(count).Select(item =>
        {
            var rawTitle = item.Element("title")?.Value ?? "";
            var sourceElement = item.Element("source")?.Value;
            var (title, source) = SplitGoogleTitle(rawTitle, sourceElement);
            var link = item.Element("link")?.Value ?? "";
            var pubDate = DateTimeOffset.TryParse(item.Element("pubDate")?.Value, out var d) ? d : (DateTimeOffset?)null;
            return new NewsItem(title, link, source, pubDate);
        }).ToList();
    }

    // 구글 뉴스 제목은 보통 "실제 제목 - 출처" 형식이라, <source> 태그가 없는 경우를 대비해 분리해 둔다.
    private static (string Title, string Source) SplitGoogleTitle(string rawTitle, string? sourceElement)
    {
        if (!string.IsNullOrWhiteSpace(sourceElement))
            return (rawTitle, sourceElement);

        var idx = rawTitle.LastIndexOf(" - ", StringComparison.Ordinal);
        return idx > 0 ? (rawTitle[..idx], rawTitle[(idx + 3)..]) : (rawTitle, "Google 뉴스");
    }

    private static async Task<List<NewsItem>> GetNaverNewsAsync(
        string? keyword, string clientId, string clientSecret, int count)
    {
        var query = string.IsNullOrWhiteSpace(keyword) ? "속보" : keyword;
        var url = "https://openapi.naver.com/v1/search/news.json" +
                  $"?query={Uri.EscapeDataString(query)}&display={Math.Min(count, 100)}&sort=date";

        using var request = new HttpRequestMessage(HttpMethod.Get, url);
        request.Headers.Add("X-Naver-Client-Id", clientId);
        request.Headers.Add("X-Naver-Client-Secret", clientSecret);

        using var response = await Http.SendAsync(request);
        response.EnsureSuccessStatusCode();

        using var doc = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        return doc.RootElement.GetProperty("items").EnumerateArray().Select(item =>
        {
            var title = CleanNaverText(item.GetProperty("title").GetString() ?? "");
            var link = item.TryGetProperty("originallink", out var o) && o.GetString() is { Length: > 0 } orig
                ? orig
                : item.GetProperty("link").GetString() ?? "";
            var pubDate = DateTimeOffset.TryParse(item.GetProperty("pubDate").GetString(), out var d)
                ? d : (DateTimeOffset?)null;
            return new NewsItem(title, link, "네이버뉴스", pubDate);
        }).ToList();
    }

    // 네이버 API는 제목에 <b> 강조 태그와 HTML 엔티티(&quot; 등)를 그대로 섞어 보낸다.
    private static string CleanNaverText(string text) => WebUtility.HtmlDecode(HtmlTagPattern.Replace(text, ""));
}
