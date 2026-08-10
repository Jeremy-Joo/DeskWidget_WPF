using System.IO;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Text.Json;

namespace DeskWidget.Services;

/// <param name="PercentUsed">5시간 세션 사용률</param>
/// <param name="ResetsAtUtc">5시간 세션 재설정 시각</param>
/// <param name="WeeklyPercentUsed">주간 전체 사용률. 계정에 따라 API가 null을 주므로 nullable.</param>
/// <param name="WeeklyResetsAtUtc">주간 재설정 시각</param>
/// <param name="FablePercentUsed">Fable 모델 주간 사용률. limits 배열의 weekly_scoped 항목에서 오며 없을 수 있다.</param>
/// <param name="FableResetsAtUtc">Fable 주간 재설정 시각</param>
public record ClaudeUsage(
    double PercentUsed,
    DateTime ResetsAtUtc,
    double? WeeklyPercentUsed = null,
    DateTime? WeeklyResetsAtUtc = null,
    double? FablePercentUsed = null,
    DateTime? FableResetsAtUtc = null);

/// <summary>
/// Claude 계정의 5시간 세션 사용량을 Anthropic OAuth usage API에서 직접 조회한다.
/// ~/.claude/.credentials.json의 OAuth 액세스 토큰을 사용 (claude CLI가 저장해 둔 것과 동일).
/// Claude 앱/CLI 실행 여부와 무관하게 항상 정확한 값을 얻을 수 있다.
/// </summary>
public class ClaudeUsageApiService
{
    private static readonly string CredentialsPath = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".claude", ".credentials.json");

    private static readonly HttpClient Http = new() { Timeout = TimeSpan.FromSeconds(10) };

    private const int MaxAttempts = 3;

    public async Task<ClaudeUsage> GetCurrentSessionUsageAsync()
    {
        for (var attempt = 1; ; attempt++)
        {
            try
            {
                return await FetchAsync();
            }
            catch when (attempt < MaxAttempts)
            {
                await Task.Delay(TimeSpan.FromSeconds(2));
            }
        }
    }

    private async Task<ClaudeUsage> FetchAsync()
    {
        var accessToken = ReadAccessToken();

        using var request = new HttpRequestMessage(HttpMethod.Get, "https://api.anthropic.com/api/oauth/usage");
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", accessToken);
        request.Headers.Add("anthropic-beta", "oauth-2025-04-20");

        using var response = await Http.SendAsync(request);
        response.EnsureSuccessStatusCode();

        using var doc = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        var fiveHour = doc.RootElement.GetProperty("five_hour");

        var percent = fiveHour.GetProperty("utilization").GetDouble();
        var resetsAt = DateTimeOffset.Parse(fiveHour.GetProperty("resets_at").GetString()!).UtcDateTime;

        // seven_day = 주간 전체 사용량. 응답에 아예 없거나 null인 계정이 있어 방어적으로 읽는다.
        double? weeklyPercent = null;
        DateTime? weeklyResetsAt = null;
        if (doc.RootElement.TryGetProperty("seven_day", out var sevenDay)
            && sevenDay.ValueKind == JsonValueKind.Object)
        {
            if (sevenDay.TryGetProperty("utilization", out var u) && u.ValueKind == JsonValueKind.Number)
                weeklyPercent = u.GetDouble();
            if (sevenDay.TryGetProperty("resets_at", out var r) && r.ValueKind == JsonValueKind.String)
                weeklyResetsAt = DateTimeOffset.Parse(r.GetString()!).UtcDateTime;
        }

        // limits 배열의 weekly_scoped 항목 중 Fable 모델 범위 사용량. 계정/시점에 따라 없을 수 있다.
        double? fablePercent = null;
        DateTime? fableResetsAt = null;
        if (doc.RootElement.TryGetProperty("limits", out var limits)
            && limits.ValueKind == JsonValueKind.Array)
        {
            foreach (var limit in limits.EnumerateArray())
            {
                if (!limit.TryGetProperty("scope", out var scope) || scope.ValueKind != JsonValueKind.Object) continue;
                if (!scope.TryGetProperty("model", out var model) || model.ValueKind != JsonValueKind.Object) continue;
                if (!model.TryGetProperty("display_name", out var name) || name.GetString() != "Fable") continue;

                if (limit.TryGetProperty("percent", out var p) && p.ValueKind == JsonValueKind.Number)
                    fablePercent = p.GetDouble();
                if (limit.TryGetProperty("resets_at", out var r) && r.ValueKind == JsonValueKind.String)
                    fableResetsAt = DateTimeOffset.Parse(r.GetString()!).UtcDateTime;
                break;
            }
        }

        return new ClaudeUsage(percent, resetsAt, weeklyPercent, weeklyResetsAt, fablePercent, fableResetsAt);
    }

    private static string ReadAccessToken()
    {
        using var doc = JsonDocument.Parse(File.ReadAllText(CredentialsPath));
        return doc.RootElement.GetProperty("claudeAiOauth").GetProperty("accessToken").GetString()!;
    }
}
