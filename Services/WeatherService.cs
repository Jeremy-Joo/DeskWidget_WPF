using System.Net.Http;
using System.Text.Json;

namespace DeskWidget.Services;

public record WeatherInfo(string City, double TemperatureC, string Emoji, string Description);

/// <summary>
/// IP 기반으로 실제 현재 위치를 조회해 그 지역 날씨를 Open-Meteo에서 가져온다.
/// 위치 조회에 실패하면 마지막으로 성공한 위치(LocationCache)를 그대로 쓰고,
/// 한 번도 성공한 적이 없을 때만 고정 좌표(경기도 화성시 병점)로 폴백한다.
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
