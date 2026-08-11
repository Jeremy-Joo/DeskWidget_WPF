using System.Net.Http;
using System.Text.Json;

namespace DeskWidget.Services;

public record WeatherInfo(string City, double TemperatureC, string Emoji, string Description);

/// <summary>
/// 날씨 위치를 결정해 Open-Meteo에서 날씨를 가져온다. 우선순위는:
/// 1) WeatherSettings.ManualCity가 설정돼 있으면 그 지역명을 지오코딩한 좌표
/// 2) IP 기반 자동 위치(ipwho.is)
/// 3) 마지막으로 성공한 위치(LocationCache)
/// 4) 고정 좌표(경기도 화성시 병점) — 한 번도 성공한 적이 없을 때만
/// IP 기반 위치는 국내 통신사 라우팅상 실제 위치와 다르게 잡히는 경우가 있어(예: 안양인데
/// 서울로 오탐) ManualCity로 오버라이드할 수 있게 했다.
/// </summary>
public class WeatherService
{
    private const double FallbackLatitude = 37.2061;
    private const double FallbackLongitude = 127.0350;
    private const string FallbackCity = "병점";

    private static readonly HttpClient Http = new() { Timeout = TimeSpan.FromSeconds(10) };

    public async Task<WeatherInfo> GetWeatherAsync()
    {
        var (lat, lon, city) = await ResolveLocationAsync();

        var url = $"https://api.open-meteo.com/v1/forecast?latitude={lat}&longitude={lon}" +
                  "&current=temperature_2m,weather_code,is_day";
        using var doc = JsonDocument.Parse(await Http.GetStringAsync(url));
        var current = doc.RootElement.GetProperty("current");

        var temp = current.GetProperty("temperature_2m").GetDouble();
        var code = current.GetProperty("weather_code").GetInt32();
        var isDay = current.GetProperty("is_day").GetInt32() == 1;

        var (emoji, desc) = Describe(code, isDay);
        return new WeatherInfo(city, temp, emoji, desc);
    }

    private static async Task<(double Lat, double Lon, string City)> ResolveLocationAsync()
    {
        var weatherSettings = WeatherSettings.Load();
        var manualCity = weatherSettings.ManualCity;

        // 설정 창의 위치 검색에서 직접 고른 좌표가 있으면 그대로 쓴다 (가장 정확함).
        if (weatherSettings is { ManualLatitude: { } manualLat, ManualLongitude: { } manualLon } && !string.IsNullOrWhiteSpace(manualCity))
            return (manualLat, manualLon, manualCity);

        if (!string.IsNullOrWhiteSpace(manualCity))
        {
            try
            {
                // 좌표 없이 지역명만 저장된 예전 설정 — Open-Meteo 지오코딩은 한글 지명을
                // 거의 못 찾으니 어디까지나 최선 시도이고, 안 되면 IP 기반으로 폴백한다.
                if (await GeocodeAsync(manualCity) is { } geocoded)
                    return geocoded;
            }
            catch { /* 지오코딩 실패 시 IP 기반 자동 위치로 폴백 */ }
        }

        try
        {
            using var doc = JsonDocument.Parse(await Http.GetStringAsync("https://ipwho.is/"));
            var root = doc.RootElement;
            if (!root.TryGetProperty("success", out var success) || !success.GetBoolean())
                throw new InvalidOperationException("ipwho.is lookup failed");

            var lat = root.GetProperty("latitude").GetDouble();
            var lon = root.GetProperty("longitude").GetDouble();
            var city = root.TryGetProperty("city", out var c) ? c.GetString() : null;

            LocationCache.Save(lat, lon, city ?? FallbackCity);
            return (lat, lon, city ?? FallbackCity);
        }
        catch
        {
            if (LocationCache.Load() is { } cached)
                return (cached.Latitude, cached.Longitude, cached.City);

            return (FallbackLatitude, FallbackLongitude, FallbackCity);
        }
    }

    private static async Task<(double Lat, double Lon, string City)?> GeocodeAsync(string query)
    {
        var url = "https://geocoding-api.open-meteo.com/v1/search" +
                  $"?name={Uri.EscapeDataString(query)}&count=1&language=ko&format=json";
        using var doc = JsonDocument.Parse(await Http.GetStringAsync(url));
        if (!doc.RootElement.TryGetProperty("results", out var results) || results.GetArrayLength() == 0)
            return null;

        var first = results[0];
        var lat = first.GetProperty("latitude").GetDouble();
        var lon = first.GetProperty("longitude").GetDouble();
        var name = first.TryGetProperty("name", out var n) ? n.GetString() : null;
        return (lat, lon, name ?? query);
    }

    private static (string Emoji, string Desc) Describe(int code, bool isDay) => code switch
    {
        0 => (isDay ? "☀️" : "🌙", "맑음"),
        1 or 2 => (isDay ? "🌤️" : "☁️", "구름 조금"),
        3 => ("☁️", "흐림"),
        45 or 48 => ("🌫️", "안개"),
        >= 51 and <= 57 => ("🌦️", "이슬비"),
        >= 61 and <= 67 => ("🌧️", "비"),
        >= 71 and <= 77 => ("🌨️", "눈"),
        80 or 81 or 82 => ("🌧️", "소나기"),
        85 or 86 => ("🌨️", "소낙눈"),
        >= 95 => ("⛈️", "뇌우"),
        _ => ("🌡", "-"),
    };
}
