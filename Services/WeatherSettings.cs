using System.IO;
using System.Text.Json;

namespace DeskWidget.Services;

/// <summary>
/// 날씨 위치를 수동으로 지정하기 위한 설정. IP 기반 자동 위치가 국내에서는
/// 실제 위치와 다르게 잡히는 경우가 있어(예: 안양인데 서울로 표시), 사용자가
/// 직접 지역명을 입력해 오버라이드할 수 있게 한다. 비워두면 자동(IP 기반)으로 동작한다.
/// </summary>
public class WeatherSettings
{
    public string? ManualCity { get; set; }

    // 검색 결과에서 지역을 선택했을 때만 채워진다. 있으면 지오코딩을 건너뛰고
    // 바로 이 좌표를 쓴다 — Open-Meteo 지오코딩이 한글 지명을 거의 못 찾기 때문.
    public double? ManualLatitude { get; set; }
    public double? ManualLongitude { get; set; }

    private static string FilePath
    {
        get
        {
            var dir = Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
                "DeskWidget");
            Directory.CreateDirectory(dir);
            return Path.Combine(dir, "weather_settings.json");
        }
    }

    public static WeatherSettings Load()
    {
        try
        {
            if (File.Exists(FilePath))
                return JsonSerializer.Deserialize<WeatherSettings>(File.ReadAllText(FilePath)) ?? new();
        }
        catch { /* 손상 시 기본값(자동) */ }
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
