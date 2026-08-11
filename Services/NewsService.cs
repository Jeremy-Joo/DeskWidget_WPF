using System.Net;
using System.Net.Http;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Xml.Linq;

namespace DeskWidget.Services;

public record NewsItem(string Title, string Link, string? Source, DateTimeOffset? PublishedAt)
{
    // 출처와 게재 시각을 한 줄로 합친 표시용 문자열 ("연합뉴스 · 3시간 전").
    public string MetaLine
    {
        get
        {
            var time = PublishedAt is { } t ? FormatRelative(t) : null;
            if (Source is null) return time ?? "";
            return time is null ? Source : $"{Source} · {time}";
        }
    }

    private static string FormatRelative(DateTimeOffset published)
    {
        var span = DateTimeOffset.Now - published;
        if (span.TotalMinutes < 1) return "방금";
        if (span.TotalMinutes < 60) return $"{(int)span.TotalMinutes}분 전";
        if (span.TotalHours < 24) return $"{(int)span.TotalHours}시간 전";
        if (span.TotalDays < 7) return $"{(int)span.TotalDays}일 전";
        return published.ToString("MM/dd");
    }
}

/// <summary>
/// Google News RSS(무료, 인증 불필요)와 네이버 뉴스 검색 API(선택, Client ID/Secret 필요)를
/// 검색어 하나로 함께 조회해 최신순으로 합친다. 네이버 자격 증명이 없으면 구글만 쓴다 —
/// 둘 중 하나가 실패해도 나머지 결과는 그대로 반환한다. 검색어(주제)는 NewsSettings.Topic을
/// 그대로 쓰며, 주제가 없으면 아무것도 가져오지 않는다 (뉴스 패널 자체를 표시하지 않는 게
/// 호출 쪽 책임이다).
/// </summary>
public class NewsService
{
    private const int DefaultCount = 5;

    private static readonly HttpClient Http = new() { Timeout = TimeSpan.FromSeconds(10) };
    private static readonly Regex HtmlTagPattern = new("<.*?>", RegexOptions.Compiled);

    public async Task<List<NewsItem>> GetNewsAsync()
    {
        var topic = NewsSettings.Load().Topic;
        if (string.IsNullOrWhiteSpace(topic)) return [];
        return await GetNewsAsync(topic, DefaultCount);
    }

    public async Task<List<NewsItem>> GetNewsAsync(string topic, int count)
    {
        if (string.IsNullOrWhiteSpace(topic)) return [];

        var settings = NewsSettings.Load();

        var googleTask = SafeAsync(GetGoogleNewsAsync(topic, count));
        var naverTask = string.IsNullOrWhiteSpace(settings.NaverClientId) || string.IsNullOrWhiteSpace(settings.NaverClientSecret)
            ? Task.FromResult(new List<NewsItem>())
            : SafeAsync(GetNaverNewsAsync(topic, settings.NaverClientId, settings.NaverClientSecret, count));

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

    private static async Task<List<NewsItem>> GetGoogleNewsAsync(string topic, int count)
    {
        var url = "https://news.google.com/rss/search?q=" + Uri.EscapeDataString(topic) + "&hl=ko&gl=KR&ceid=KR:ko";
        var xml = await Http.GetStringAsync(url);
        var doc = XDocument.Parse(xml);

        return doc.Descendants("item")
            .Take(count)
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

        var pubDateRaw = item.Element("pubDate")?.Value;
        var publishedAt = pubDateRaw != null && DateTimeOffset.TryParse(pubDateRaw, out var parsed)
            ? parsed
            : (DateTimeOffset?)null;

        return new NewsItem(title, link, source, publishedAt);
    }

    private static async Task<List<NewsItem>> GetNaverNewsAsync(string topic, string clientId, string clientSecret, int count)
    {
        var url = "https://openapi.naver.com/v1/search/news.json" +
                  $"?query={Uri.EscapeDataString(topic)}&display={Math.Min(count, 100)}&sort=date";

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
