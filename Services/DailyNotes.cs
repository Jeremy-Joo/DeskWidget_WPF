using System.Collections.ObjectModel;
using System.IO;
using System.Text.Json;

namespace DeskWidget.Services;

public class DailyNotes
{
    public DateOnly Date { get; set; } = DateOnly.FromDateTime(DateTime.Now);
    public ObservableCollection<string> Todos { get; set; } = new();
    public ObservableCollection<string> Dones { get; set; } = new();

    private static string FilePath
    {
        get
        {
            var dir = Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
                "DeskWidget");
            Directory.CreateDirectory(dir);
            return Path.Combine(dir, "daily_notes.json");
        }
    }

    // 날짜가 바뀌면 어제 내용은 버리고 오늘 것으로 새로 시작
    public static DailyNotes Load()
    {
        try
        {
            if (File.Exists(FilePath))
            {
                var loaded = JsonSerializer.Deserialize<DailyNotes>(File.ReadAllText(FilePath));
                if (loaded != null && loaded.Date == DateOnly.FromDateTime(DateTime.Now))
                    return loaded;
            }
        }
        catch { /* 손상 시 새로 시작 */ }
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
