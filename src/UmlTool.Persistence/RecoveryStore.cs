using System.Text.Json;
using UmlTool.Core.Model;

namespace UmlTool.Persistence;

/// <summary>A helyreállítási mentés adatai: melyik fájlból dolgoztunk (ha volt), mikor készült, és a projekt neve.</summary>
public sealed record RecoveryInfo(string? OriginalPath, DateTime SavedAtUtc, string? Name);

/// <summary>
/// Az automatikus mentés tárolója: egyetlen helyreállítási projekt (<c>recovery.umlproj</c>) és egy kísérőfájl (<c>recovery.json</c>)
/// a megadott mappában. A mentés atomi (a projektfájl ideiglenes fájlon át íródik), a meglévő mentést csak a sikeres új írás
/// váltja le. Szándékos kilépéskor vagy mentéskor a tároló törlődik, így csak az összeomlás vagy a váratlan bezárás után marad
/// helyreállítható mentés.
/// </summary>
public sealed class RecoveryStore
{
    private readonly UmlProjectStore _store = new();

    public RecoveryStore(string directory) => Directory = directory;

    public string Directory { get; }

    public string ProjectPath => Path.Combine(Directory, "recovery.umlproj");

    private string InfoPath => Path.Combine(Directory, "recovery.json");

    /// <summary>A helyreállítási mentés adatai; null, ha nincs mentés. Hiányzó vagy sérült kísérőfájlnál is van mentés (a fájl ideje a mentési idő).</summary>
    public RecoveryInfo? TryRead()
    {
        if (!File.Exists(ProjectPath)) return null;

        try
        {
            if (File.Exists(InfoPath) && JsonSerializer.Deserialize<RecoveryInfo>(File.ReadAllText(InfoPath)) is { } info) return info;
        }
        catch (Exception ex) when (ex is JsonException or IOException or UnauthorizedAccessException)
        {
            // Sérült kísérőfájl: a projekt maga még visszaállítható.
        }
        return new RecoveryInfo(null, File.GetLastWriteTimeUtc(ProjectPath), null);
    }

    /// <summary>
    /// A modell mentése. Igaz, ha sikerült; az írási hiba (például tele a lemez) nem dob kivételt, mert az automatikus mentés
    /// sosem akaszthatja meg a munkát.
    /// </summary>
    public bool Write(UmlModel model, string? originalPath, DateTime nowUtc)
    {
        try
        {
            System.IO.Directory.CreateDirectory(Directory);
            _store.Save(new UmlProject { Model = model }, ProjectPath);

            var info = new RecoveryInfo(originalPath, nowUtc, model.Name);
            File.WriteAllText(InfoPath, JsonSerializer.Serialize(info, new JsonSerializerOptions { WriteIndented = true }));
            return true;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return false;
        }
    }

    /// <summary>A helyreállítási projekt betöltése; hibás fájlnál a tároló kivételt dob (a hívó üzenetet ad róla).</summary>
    public UmlProject Load() => _store.Load(ProjectPath);

    public void Clear()
    {
        try
        {
            if (File.Exists(ProjectPath)) File.Delete(ProjectPath);
            if (File.Exists(InfoPath)) File.Delete(InfoPath);
            if (File.Exists(ProjectPath + ".tmp")) File.Delete(ProjectPath + ".tmp");
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // A törlés elmaradása legfeljebb egy felesleges felkínált helyreállítást okoz.
        }
    }
}
