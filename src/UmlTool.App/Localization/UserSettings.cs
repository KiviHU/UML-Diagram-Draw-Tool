using System.Text.Json;
using System.Text.Json.Serialization;
using UmlTool.Core.Model;

namespace UmlTool.App.Localization;

/// <summary>Felhasználói beállítások (egyelőre csak a nyelv). A fájl a felhasználói adatmappában él.</summary>
public sealed class UserSettings
{
    public string? Language { get; set; }

    /// <summary>A kezelőfelület témájának azonosítója (light, dark); üres vagy ismeretlen esetén világos.</summary>
    public string? Theme { get; set; }

    /// <summary>Igaz: a képexport az aktuális téma színeivel készül; hamis (alapérték): mindig a világos témával, fehér háttérrel.</summary>
    public bool ExportWithTheme { get; set; }

    /// <summary>Az új tulajdonság láthatósága, ha a beírt szöveg elején nincs jel (+ - # ~). Alapérték: privát.</summary>
    [JsonConverter(typeof(JsonStringEnumConverter<Visibility>))]
    public Visibility DefaultPropertyVisibility { get; set; } = Visibility.Private;

    /// <summary>Az új művelet láthatósága, ha a beírt szöveg elején nincs jel. Alapérték: publikus.</summary>
    [JsonConverter(typeof(JsonStringEnumConverter<Visibility>))]
    public Visibility DefaultOperationVisibility { get; set; } = Visibility.Public;

    /// <summary>Igaz, ha a parancsikon létrehozását már felajánlottuk (csak az első indításkor kérdezünk).</summary>
    public bool ShortcutOffered { get; set; }

    /// <summary>A legutóbb használt mappa a fájlválasztókhoz (megnyitás, mentés, import, export).</summary>
    public string? LastDirectory { get; set; }

    /// <summary>Az automatikus mentés (összeomlás utáni helyreállításhoz) be van-e kapcsolva.</summary>
    public bool AutosaveEnabled { get; set; } = true;

    /// <summary>Az automatikus mentések legkisebb távolsága másodpercben (10 és 600 közé szorítva).</summary>
    public int AutosaveIntervalSeconds { get; set; } = 30;

    public const int MinAutosaveSeconds = 10;
    public const int MaxAutosaveSeconds = 600;

    public static string RecoveryDirectory => Path.Combine(DataDirectory, "recovery");

    /// <summary>
    /// A felhasználói adatmappa (beállítások, nyelvi csomagok, helyreállítási mentés). Az UMLTOOL_DATA környezeti változóval
    /// áthelyezhető (hordozható használat, kipróbálás); egyébként az alkalmazásadat-mappa UmlTool almappája.
    /// </summary>
    public static string DataDirectory => Environment.GetEnvironmentVariable("UMLTOOL_DATA") is { Length: > 0 } custom
        ? custom
        : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "UmlTool");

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
