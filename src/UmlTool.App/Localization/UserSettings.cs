using System.Text.Json;

namespace UmlTool.App.Localization;

/// <summary>Felhasználói beállítások (egyelőre csak a nyelv). A fájl a felhasználói adatmappában él.</summary>
public sealed class UserSettings
{
    public string? Language { get; set; }

    /// <summary>A legutóbb használt mappa a fájlválasztókhoz (megnyitás, mentés, import, export).</summary>
    public string? LastDirectory { get; set; }

    public static string DataDirectory => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "UmlTool");

    public static string UserLangDirectory => Path.Combine(DataDirectory, "lang");

    private static string FilePath => Path.Combine(DataDirectory, "settings.json");

    public static UserSettings Load()
    {
        try
        {
            if (File.Exists(FilePath))
                return JsonSerializer.Deserialize<UserSettings>(File.ReadAllText(FilePath)) ?? new UserSettings();
        }
        catch (Exception ex) when (ex is JsonException or IOException or UnauthorizedAccessException)
        {
            // Sérült beállításfájl: alapértékekkel indulunk, a következő mentés felülírja.
        }
        return new UserSettings();
    }

    public void Save()
    {
        try
        {
            Directory.CreateDirectory(DataDirectory);
            File.WriteAllText(FilePath, JsonSerializer.Serialize(this, new JsonSerializerOptions { WriteIndented = true }));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // A beállítás elvesztése nem végzetes.
        }
    }
}
