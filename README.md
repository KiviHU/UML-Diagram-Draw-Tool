# UML Diagram Draw Tool

Modelio-helyettesítő UML-diagramszerkesztő a **Szoftvertechnológia és -technikák** tárgyhoz. A tárgy öt diagramtípusát tudja:
**osztály-, állapotgép-, aktivitás-, szekvencia- és használati eset diagram**. Windowson és Linuxon is fut, saját projektfájlba ment,
és a Modelio XMI formátumát is érti (import és export).

## Futtatás

A kiadások (GitHub → Releases) **önálló csomagok**: nem kell hozzá .NET telepítése.

- **Windows:** csomagold ki a `UmlTool-win-x64.zip`-et, és indítsd az `UmlTool.exe`-t.
- **Linux:** csomagold ki a `UmlTool-linux-x64.zip`-et, `chmod +x UmlTool`, majd `./UmlTool`. Waylanden, ha a megjelenítés hibás,
  indítsd `UMLTOOL_VIDEODRIVER=x11 ./UmlTool` formában.

Parancsikon telepítő nélkül: a kicsomagolt alkalmazás az első indításkor felajánlja a Start menü / alkalmazásmenü és az
Asztal parancsikonját (később: Súgó → Parancsikon létrehozása).

Fájl megnyitása indításkor: `UmlTool fajl.umlproj` (vagy `.xmi`).

### Telepítő (opcionális)

A csomagban egy felhasználói telepítő is van, rendszergazdai jog nélkül: másolja a programot, parancsikont tesz a Start menübe
illetve az alkalmazásmenübe, ikont ad az alkalmazásnak, és társítja a `.umlproj` fájlokat.

- **Windows:** dupla kattintás az `install.cmd`-re (vagy `./install.ps1`; `-Desktop` Asztali parancsikonnal). Telepítési hely:
  `%LOCALAPPDATA%\Programs\UmlTool`. Eltávolítás: Alkalmazások és funkciók, vagy `install.cmd -Uninstall`.
- **Linux:** `./install.sh`. Telepítési hely: `~/.local/share/UmlTool`, parancs: `umltool`. Eltávolítás: `./install.sh --uninstall`.

Az eltávolítás a beállításaidat és a helyreállítási mentést megtartja (`--purge` / `-Purge` törli őket is).
A beállítások, a panelek elrendezése (`imgui.ini`), a nyelvi csomagok és az automatikus mentés helye:
`%APPDATA%\UmlTool` Windowson, `~/.config/UmlTool` Linuxon (az `UMLTOOL_DATA` környezeti változóval áthelyezhető).

A harmadik felek licencei a csomagban a `THIRD-PARTY-NOTICES.txt` fájlban vannak.

## Használat röviden

| Mit | Hogyan |
|---|---|
| Új diagram | Diagram menü → Új … diagram (több diagram egy projektben, fülekkel; Ctrl+W bezár) |
| Elem felvétele | eszköztár gombja, majd kattintás a vászonra; vagy jobb gomb a vásznon |
| Kapcsolat | a kapcsolat eszköze, majd húzás az egyik elemről a másikra |
| Szerkesztés | dupla kattintás vagy F2 a névre; a részletek a Tulajdonságok panelen |
| Törlés | Del (a modellből is), Shift+Del (csak a diagramról); a modellböngészőben jobb gomb vagy Del |
| Visszavonás | Ctrl+Z, Ctrl+Y (minden művelet visszavonható) |
| Másolás | Ctrl+C / X / V (osztály- és aktivitásdiagramon) |
| Automatikus elrendezés | Ctrl+L |
| Mentés, megnyitás | Ctrl+S, Ctrl+Shift+S, Ctrl+O (`.umlproj`) |
| Import, export | Fájl → XMI import / export (Modelio), Kép export (PNG, SVG) |
| Nézet | görgő = görgetés, Ctrl+görgő = nagyítás, Szóköz+húzás vagy középső gomb = pásztázás, Ctrl+0 = illesztés |

A munkád **automatikusan mentődik** (alapértelmezés szerint 30 másodpercenként, Nézet → Beállítások): ha az alkalmazás
összeomlik, a következő indításkor felajánlja a visszaállítást. Új projekt, megnyitás és kilépés előtt a mentetlen
változtatásokról megerősítést kér.

A **téma** (Világos, Sötét, Rajzlap, Neon) a Nézet → Téma menüben vagy az eszköztár palettaikonjával váltható, és megmarad a következő indításra. A képexport alapból mindig a
világos témával, fehér háttérrel készül; a Nézet → Beállítások alatt átállítható az aktuális téma színeire.

### Diagramtípusok

- **Osztálydiagram:** osztály, interfész, felsorolás, csomag; asszociáció (multiplicitás, szerepnév, navigálhatóság), aggregáció,
  kompozíció, általánosítás, interfész megvalósítása, függőség; absztrakt és statikus tagok, kezdőérték.
- **Állapotgép:** állapot (entry/do/exit), összetett állapot és régiók, alállapotgép, pszeudoállapotok, átmenet `trigger [guard] / effect`.
- **Aktivitásdiagram:** akció, hívás, döntés és összevonás, fork/join, objektum, esemény fogadása és küldése, időesemény,
  partíciók (sávok), őrfeltétel és súly a folyamokon.
- **Szekvenciadiagram:** életvonal és aktor, szinkron/aszinkron/válasz/létrehozás/megszüntetés üzenet, belső hívás, aktivációs
  sáv, kombinált fragmens (alt, opt, loop, par). Az üzenet helyét az idősorrend adja: a húzás magassága dönti el, hová kerül.
- **Használati eset diagram:** szereplő (elsődleges és másodlagos), használati eset kiterjesztési pontokkal, **rendszerhatár**
  (amit a Modelio nem tud), asszociáció multiplicitással, általánosítás, include, extend.

## Fordítás

Szükséges: [.NET 10 SDK](https://dotnet.microsoft.com/download).

```bash
dotnet build UmlTool.slnx
dotnet test UmlTool.slnx
dotnet run --project src/UmlTool.App
```

Önálló csomag készítése:

```bash
dotnet publish src/UmlTool.App/UmlTool.App.csproj -c Release -r win-x64 --self-contained -o publish/win-x64
```

Az indulás ellenőrzése a csomagolt alkalmazáson: `UmlTool --smoke` (néhány képkockát fut, megnyitja az öt diagramtípust,
exportál és ment, majd kilép; 0 a siker). A CI Linuxon `xvfb` alatt futtatja.

## Felépítés

| Projekt | Feladat |
|---|---|
| `UmlTool.Core` | modell, parancsok (visszavonás), validáció, szintaxis; nincs UI-függése |
| `UmlTool.Rendering` | jelölésrajzolók egy `IDrawSurface` mögött (képernyő, SVG, PNG), eszközök, találatvizsgálat |
| `UmlTool.Layout` | automatikus elrendezés (rétegzett, állapotgép, aktivitás, szekvencia, használati eset) |
| `UmlTool.Interop.Xmi` | XMI import és export (Eclipse UML2 / Modelio „Objing" nyelvjárás) |
| `UmlTool.Persistence` | `.umlproj` mentés és betöltés, helyreállítási mentés |
| `UmlTool.App` | SDL2 + Dear ImGui felület (dokkolható panelek), magyar és angol nyelv |
| `tests/UmlTool.Tests` | xUnit tesztek |

A részletes terv és a követelmények: [PLAN.md](PLAN.md).

## Ismert korlátok

- A Modelio XMI-je a modellt tartalmazza, a diagram rajzát (pozíciókat) nem: importnál az automatikus elrendezés dönt.
- Az XMI import jelenleg a támogatott elemeket olvassa; az ismeretlen elemeket átugorja (és jelzi).
- Minősített asszociáció és az aktivitás kivételjelölése (villám) még nincs.
- Egy XMI fájlban vegyes (több diagramtípusú) tartalomnál az osztálydiagram a döntő.
