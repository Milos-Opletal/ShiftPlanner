using System.Text.Json;

namespace ShiftPlanner.IO;

/// <summary>
/// Local application settings saved to settings.json next to the executable (ignored by Git).
/// </summary>
public class AppSettings
{
    private static readonly string FilePath = Path.Combine(AppContext.BaseDirectory, "settings.json");
    private static readonly JsonSerializerOptions JsonOptions = new() { WriteIndented = true };

    public string SenderEmail { get; set; } = "";
    public string EmailApiKey { get; set; } = "";

    public static AppSettings Load()
    {
        if (!File.Exists(FilePath)) return new AppSettings();
        try
        {
            return JsonSerializer.Deserialize<AppSettings>(File.ReadAllText(FilePath), JsonOptions) ?? new AppSettings();
        }
        catch
        {
            return new AppSettings();
        }
    }

    public void Save()
    {
        File.WriteAllText(FilePath, JsonSerializer.Serialize(this, JsonOptions));
    }
}
