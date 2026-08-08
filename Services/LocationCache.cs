using System.IO;
using System.Text.Json;

namespace DeskWidget.Services;

/// <summary>
/// 마지막으로 성공한 IP 위치 조회 결과를 디스크에 남긴다.
/// 위치 조회가 실패해도 직전 위치를 그대로 쓰기 위한 것.
/// </summary>
public class LocationCache
{
    public double Latitude { get; set; }
    public double Longitude { get; set; }
    public string City { get; set; } = "";
    public DateTime FetchedAtUtc { get; set; }

    private static string FilePath
    {
        get
        {
            var dir = Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
                "DeskWidget");
            Directory.CreateDirectory(dir);
            return Path.Combine(dir, "location_cache.json");
        }
    }

    public static LocationCache? Load()
    {
        try
        {
            if (File.Exists(FilePath))
                return JsonSerializer.Deserialize<LocationCache>(File.ReadAllText(FilePath));
        }
        catch { /* 손상 시 캐시 없음으로 취급 */ }
        return null;
    }

    public static void Save(double latitude, double longitude, string city)
    {
        try
        {
            var cache = new LocationCache
            {
                Latitude = latitude,
                Longitude = longitude,
                City = city,
                FetchedAtUtc = DateTime.UtcNow,
            };
            File.WriteAllText(FilePath, JsonSerializer.Serialize(cache));
        }
        catch { /* 저장 실패는 무시 */ }
    }
}
