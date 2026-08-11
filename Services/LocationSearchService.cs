using System.Net.Http;
using System.Text.Json;

namespace DeskWidget.Services;

public record LocationResult(string DisplayName, string ShortName, double Latitude, double Longitude);

/// <summary>
/// Nominatim(OpenStreetMap)으로 지명을 검색한다. 설정 창의 날씨 위치 검색에 쓴다.
/// Open-Meteo 지오코딩(WeatherService.GeocodeAsync)은 한글 지명을 거의 인식하지
/// 못해서("병점" 검색 시 빈 결과) 별도로 이 서비스를 쓴다.
/// </summary>
public class LocationSearchService
{
    private static readonly HttpClient Http = new() { Timeout = TimeSpan.FromSeconds(10) };

    static LocationSearchService()
    {
        // Nominatim 사용 정책상 식별 가능한 User-Agent가 필수.
        Http.DefaultRequestHeaders.UserAgent.ParseAdd("DeskWidget/1.0 (personal desktop widget)");
    }

    public async Task<List<LocationResult>> SearchAsync(string query)
    {
        if (string.IsNullOrWhiteSpace(query)) return [];

        var url = "https://nominatim.openstreetmap.org/search" +
                  $"?q={Uri.EscapeDataString(query)}&format=json&accept-language=ko&limit=6";
        using var doc = JsonDocument.Parse(await Http.GetStringAsync(url));

        var results = new List<LocationResult>();
        foreach (var item in doc.RootElement.EnumerateArray())
        {
            var name = item.TryGetProperty("name", out var n) ? n.GetString() : null;
            var display = item.TryGetProperty("display_name", out var d) ? d.GetString() : null;
            if (display is null) continue;
            if (!double.TryParse(item.GetProperty("lat").GetString(), out var lat)) continue;
            if (!double.TryParse(item.GetProperty("lon").GetString(), out var lon)) continue;

            results.Add(new LocationResult(display, string.IsNullOrWhiteSpace(name) ? display : name!, lat, lon));
        }
        return results;
    }
}
