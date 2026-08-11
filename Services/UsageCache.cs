using System.IO;
using System.Text.Json;

namespace DeskWidget.Services;

/// <summary>
/// 마지막으로 성공한 사용량 조회 결과를 디스크에 남긴다.
/// 조회가 실패해도 직전 값을 계속 보여주기 위한 것이고,
/// 앱을 껐다 켠 직후 첫 조회가 실패하는 경우까지 덮으려고 파일로 저장한다.
/// </summary>
public class UsageCache
{
    public double PercentUsed { get; set; }
    public DateTime ResetsAtUtc { get; set; }
    public double? WeeklyPercentUsed { get; set; }
    public DateTime? WeeklyResetsAtUtc { get; set; }
    public double? FablePercentUsed { get; set; }
    public DateTime? FableResetsAtUtc { get; set; }

    /// <summary>이 값을 실제로 조회해 온 시각. "언제 기준 값인지" 표시에 쓴다.</summary>
    public DateTime FetchedAtUtc { get; set; }

    private static string FilePath
    {
        get
        {
            var dir = Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
                "DeskWidget");
            Directory.CreateDirectory(dir);
            return Path.Combine(dir, "usage_cache.json");
        }
    }

    public static UsageCache? Load()
    {
        try
        {
            if (File.Exists(FilePath))
                return JsonSerializer.Deserialize<UsageCache>(File.ReadAllText(FilePath));
        }
        catch { /* 손상 시 캐시 없음으로 취급 */ }
        return null;
    }

    public static void Save(ClaudeUsage usage)
    {
        try
        {
            var cache = new UsageCache
            {
                PercentUsed = usage.PercentUsed,
                ResetsAtUtc = usage.ResetsAtUtc,
                WeeklyPercentUsed = usage.WeeklyPercentUsed,
                WeeklyResetsAtUtc = usage.WeeklyResetsAtUtc,
                FablePercentUsed = usage.FablePercentUsed,
                FableResetsAtUtc = usage.FableResetsAtUtc,
                FetchedAtUtc = DateTime.UtcNow,
            };
            File.WriteAllText(FilePath, JsonSerializer.Serialize(cache));
        }
        catch { /* 저장 실패는 무시 */ }
    }

    public ClaudeUsage ToUsage() =>
        new(PercentUsed, ResetsAtUtc, WeeklyPercentUsed, WeeklyResetsAtUtc, FablePercentUsed, FableResetsAtUtc);
}
