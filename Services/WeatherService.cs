using System.Net.Http;
using System.Text.Json;

namespace DeskWidget.Services;

public record WeatherInfo(string City, double TemperatureC, string Emoji, string Description);

/// <summary>
/// 고정 위치(경기도 화성시 병점)의 날씨를 Open-Meteo에서 가져온다. 무료·키 불필요.
/// IP 기반 위치 조회는 통신사 라우팅상 실제 위치와 다르게 잡히는 경우가 있어(예: 성남시로 오탐)
/// 고정 좌표로 전환했다.
/// </summary>
public class WeatherService
{
    private const double Latitude = 37.2061;
    private const double Longitude = 127.0350;
    private const string City = "병점";

    private static readonly HttpClient Http = new() { Timeout = TimeSpan.FromSeconds(10) };

    public async Task<WeatherInfo> GetWeatherAsync()
    {
        var url = $"https://api.open-meteo.com/v1/forecast?latitude={Latitude}&longitude={Longitude}" +
                  "&current=temperature_2m,weather_code,is_day";
        using var doc = JsonDocument.Parse(await Http.GetStringAsync(url));
        var current = doc.RootElement.GetProperty("current");

        var temp = current.GetProperty("temperature_2m").GetDouble();
        var code = current.GetProperty("weather_code").GetInt32();
        var isDay = current.GetProperty("is_day").GetInt32() == 1;

        var (emoji, desc) = Describe(code, isDay);
        return new WeatherInfo(City, temp, emoji, desc);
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
