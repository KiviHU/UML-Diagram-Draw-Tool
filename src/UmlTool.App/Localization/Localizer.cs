using System.Globalization;
using System.Text.Json;

namespace UmlTool.App.Localization;

public sealed record LanguageInfo(string Code, string Name);

/// <summary>
/// Nyelvi csomagok kezelése. Egy csomag egy {"kulcs": "szöveg"} JSON fájl (a fájlnév a nyelvkód, a "_name" kulcs
/// a megjelenített név). Hiányzó kulcsnál az angol szöveg, végső esetben maga a kulcs jelenik meg.
/// </summary>
public sealed class Localizer
{
    public const string FallbackCode = "en";
    public const string NameKey = "_name";

    private readonly Dictionary<string, Dictionary<string, string>> _packs = new(StringComparer.OrdinalIgnoreCase);

    public string Current { get; private set; } = FallbackCode;

    public IReadOnlyList<LanguageInfo> Languages =>
        _packs.Select(p => new LanguageInfo(p.Key, p.Value.GetValueOrDefault(NameKey, p.Key)))
              .OrderBy(l => l.Name, StringComparer.CurrentCultureIgnoreCase)
              .ToList();

    /// <summary>
    /// Betölti a mappa összes *.json csomagját. Ugyanazon nyelvkódnál a később betöltött kulcsai felülírják a korábbiakat
    /// (így a felhasználói mappa módosíthatja a mellékelt csomagot). A hibás fájlokat kihagyja, és visszaadja a nevüket.
    /// </summary>
    public IReadOnlyList<string> LoadDirectory(string directory)
    {
        var failed = new List<string>();
        if (!Directory.Exists(directory)) return failed;

        foreach (var file in Directory.EnumerateFiles(directory, "*.json").Order())
        {
            try
            {
                var strings = JsonSerializer.Deserialize<Dictionary<string, string>>(File.ReadAllText(file));
                if (strings is null) { failed.Add(file); continue; }
                Merge(Path.GetFileNameWithoutExtension(file), strings);
            }
            catch (Exception ex) when (ex is JsonException or IOException or UnauthorizedAccessException)
            {
                failed.Add(file);
            }
        }
        return failed;
    }

    public void Merge(string code, IReadOnlyDictionary<string, string> strings)
    {
        if (!_packs.TryGetValue(code, out var pack))
            _packs[code] = pack = new Dictionary<string, string>();
        foreach (var (key, value) in strings) pack[key] = value;
    }

    public bool SetLanguage(string code)
    {
        if (!_packs.ContainsKey(code)) return false;
        Current = _packs.Keys.First(k => string.Equals(k, code, StringComparison.OrdinalIgnoreCase));
        return true;
    }

    public bool Has(string key) => Lookup(key) is not null;

    public string T(string key) => Lookup(key) ?? key;

    public string T(string key, params object[] args)
    {
        var text = T(key);
        try { return string.Format(CultureInfo.CurrentCulture, text, args); }
        catch (FormatException) { return text; } // hibás nyelvi csomag ne omlassza össze a felületet
    }

    private string? Lookup(string key)
    {
        if (_packs.TryGetValue(Current, out var pack) && pack.TryGetValue(key, out var text)) return text;
        if (_packs.TryGetValue(FallbackCode, out var fallback) && fallback.TryGetValue(key, out text)) return text;
        return null;
    }
}
