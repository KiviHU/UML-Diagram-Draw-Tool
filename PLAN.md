# UML Diagram Draw Tool – Rendszerterv

Állapot: 2026. nov. 15. (elfogadott terv), élő változata a Claude dokumentumban. Módosítva 2026. nov. 17-én: a tárgy öt diagramtípusa miatt a használati eset (use case) diagram a kötelező hatókörbe került.
Csapat: 4 fejlesztő. Határidő: 1 hét (2026. nov. 16–22.).

## Áttekintés és célok

Egy hét alatt elkészül egy C#-ban írt, Windowson és Linuxon egyaránt futó asztali UML-szerkesztő MVP-je, amely a Modelio helyett használható laborfeladatokhoz. Az ablakkezelést SDL2 végzi, a felhasználói felület és a vászon egyetlen renderelési úton készül.

Amiben jobb lesz a Modelio-nál:

- **Gyors és könnyű:** natív .NET alkalmazás JVM és Eclipse RCP nélkül. A cél kevesebb mint 2 mp-es indulás és 200 MB alatti memóriahasználat.
- **Egyszerű felület:** egy ablak, eszköztár, vászon és tulajdonságpanel, perspektívák és nézetrengeteg nélkül.
- **Billentyűbarát:** minden gyakori művelethez tartozik gyorsbillentyű, a címkék helyben szerkeszthetők.
- **Modelio-kompatibilis:** a Modelio XMI exportja beolvasható, és a saját export visszaolvasható a Modelióba.

**Az MVP hatóköre:** a tárgyban oktatott öt diagramtípus (osztály-, állapotgép-, aktivitás-, szekvencia- és használati eset diagram) létrehozása és szerkesztése, saját projektfájlba mentés, XMI import és export, valamint PNG/SVG kép export.

**Nem cél az első héten:** kódgenerálás, BPMN és SysML, többfelhasználós szerkesztés, beépülő modulok és a további UML diagramtípusok (komponens, telepítési, objektum). Ezek a második körre maradnak.

## Követelmények

Az MVP akkor kész, ha egy Modelio-ban készült laborfeladat (például a `lab02_3.xmi`) beolvasható, szerkeszthető, elmenthető és visszaexportálható mindkét operációs rendszeren.

### Funkcionális követelmények

| ID | Követelmény | Prioritás |
| --- | --- | --- |
| F1 | Projekt létrehozása, megnyitása, mentése (saját `.umlproj` formátum) | Kötelező |
| F2 | Osztálydiagram: osztály, interfész, felsorolás, attribútum, művelet, asszociáció (multiplicitás, szerepnév, navigálhatóság, aggregáció, kompozíció), általánosítás, interfész-megvalósítás, függőség, csomag; statikus tag aláhúzással, láthatóság (`+ - # ~`), absztrakt osztály dőlt névvel, sztereotípiák (`«interface»`, `«enumeration»`, függőségen `«use»`, `«create»`, `«destroy»`), a kezdőérték megjelenítése; a tárgyban tanított bővítés: minősített asszociáció (qualifier) | Kötelező |
| F3 | Állapotgép-diagram: kezdő- és végállapot, állapot entry/do/exit viselkedéssel, összetett állapot, átmenet trigger/guard/effect címkével, choice és junction, terminate pszeudoállapot, régiók (ortogonális összetett állapot), fork és join; a tárgyban tanított bővítés: alállapotgép, sekély és mély történet (H, H\*), be- és kilépési pont | Kötelező |
| F4 | Aktivitásdiagram: akció, kezdő- és végcsomópont, döntés/összevonás, fork/join, vezérlési és objektumfolyam guarddal, partíció (swimlane), flow final, hívás aktivitás (hierarchikus dekompozíció), esemény fogadása és küldése, időesemény; a tárgyban tanított bővítés: objektumcsomópont pinnel | Kötelező |
| F5 | Szekvenciadiagram: életvonal (`név: típus`, példányok), szinkron, aszinkron és válaszüzenet, belső (saját) üzenet, létrehozás (`«create»`, később induló életvonal) és megszüntetés, végrehajtási sáv, kombinált fragmens (alt, opt, loop, par) | Kötelező |
| F6 | Szerkesztés: kijelölés, többes kijelölés, mozgatás, átméretezés, törlés, másolás/beillesztés, helyben címkeszerkesztés, korlátlan visszavonás/újra | Kötelező |
| F7 | Navigáció: nagyítás (10–400%), pásztázás, „kitöltés”, rács és rácsra igazítás | Kötelező |
| F8 | Modellböngésző: a modell elemei fában, egy elem több diagramon is megjelenhet | Kötelező |
| F9 | XMI import (Eclipse UML2 3.0.0, XMI 2.1, Modelio export) automatikus elrendezéssel | Kötelező |
| F10 | XMI export ugyanebben a dialektusban, Modelióba visszaolvashatóan | Kötelező |
| F11 | Diagram export PNG és SVG formátumba | Kötelező |
| F12 | Alapvető modellvalidáció (üres név, lóg az él, dupla név egy csomagban) | Kívánatos |
| F13 | Automatikus mentés és helyreállítás összeomlás után | Kívánatos |
| F14 | Nyelvi csomagok: a teljes felület magyarul és angolul érhető el, futásidőben váltható, új nyelv a program újrafordítása nélkül, egy fájl hozzáadásával telepíthető | Kötelező |
| F15 | Használati eset (use case) diagram: szereplő, használati eset, rendszerhatár (subject), asszociáció, include, extend, általánosítás (szereplők és használati esetek között is), elsődleges és másodlagos szereplő sztereotípiával, multiplicitás (alapesetben 1..1), kiterjesztési pont az extendnél; a Modelio által nem támogatott rendszerhatár jelölése is | Kötelező |

### Nem funkcionális követelmények

| ID | Követelmény |
| --- | --- |
| N1 | Platform: Windows 10/11 x64 és Linux x64 (X11 és Wayland), ugyanabból a kódbázisból |
| N2 | Ablakkezelés, bemenet és renderelés SDL2-vel; nincs WinForms, WPF vagy GTK függőség |
| N3 | Teljesítmény: 60 FPS egy 200 elemes diagramon, indulás 2 mp alatt, tétlen állapotban közel 0% CPU |
| N4 | HiDPI-támogatás (125–200% skálázás) és éles szöveg minden nagyításnál |
| N5 | Magyar ékezetek (ő, ű) helyes megjelenítése és bevitele |
| N6 | Terjesztés: önálló (self-contained) build, telepítés nélkül futtatható, a natív könyvtárak mellékelve |
| N7 | Adatbiztonság: a mentés atomi (ideiglenes fájl, majd átnevezés), és az XMI beolvasás DTD nélkül történik |
| N8 | Lokalizáció: a felhasználónak látható szöveg nem kerülhet beégetve a kódba, minden a nyelvi csomagokból jön (kulcs alapján); az alapértelmezett nyelv a rendszernyelv, ismeretlen nyelvnél angol |

## Technológiai stack

Az alkalmazás .NET 10-en fut, az SDL2 adja az ablakot és a renderert, a felületet és a vásznat pedig a Dear ImGui rajzolja ugyanazzal a rajzolólistával. Így egyetlen grafikus út van, és mindkét platformon ugyanaz a kód fut.

| Réteg | Választás | Indoklás |
| --- | --- | --- |
| Futtatókörnyezet | .NET 10 (LTS), C# 14 | A meglévő projekt már `net10.0`-ra céloz |
| Ablak, bemenet, renderer | SDL2 a `ppy.SDL2-CS` NuGet csomaggal | Karbantartott C# binding |
| Felhasználói felület | Dear ImGui a `Hexa.NET.ImGui` csomaggal (docking-ág) | Gyorsan fejleszthető eszköz-UI (menü, panelek, fák, űrlapok) |
| ImGui backend | Saját SDL_Renderer backend (`SDL_RenderGeometryRaw`) | Kb. 250 sor, nem kell hozzá OpenGL kötés |
| Vászonrajzolás | ImGui `ImDrawList` egy saját `IDrawSurface` interfész mögött | Ugyanaz a jelölésrajzoló kód vászonra és SVG-be is rajzol |
| Betűtípus | Mellékelt Noto Sans, Latin Extended-A tartománnyal | Ő és Ű megjelenítése, minden platformon azonos kinézet |
| XMI | `System.Xml.Linq` | Már ezt használják a meglévő importerek |
| Projektfájl | `System.Text.Json`, forrásgenerált szerializálóval | Gyors, AOT- és trimmelésbarát |
| PNG export | `StbImageWriteSharp` | Tiszta C#, nincs natív függőség |
| SVG export | Saját `SvgDrawSurface` | Egyszerű szöveges kimenet |
| Fájlválasztó | Saját ImGui fájlböngésző | Az SDL2-nek nincs natív fájlválasztója |
| Lokalizáció | Saját, egyszerű `Loc` szolgáltatás, nyelvenként egy JSON fájllal (`Assets/Lang/hu.json`, `en.json`) | Nincs külső függőség, a fájl a program mellé másolva szerkeszthető és bővíthető, a `System.Text.Json` már a stack része |
| Tesztelés | xUnit | .NET szabvány, CI-ban mindkét OS-en fut |

Az SDL2 a követelmény szerint marad, de a platformréteg egy vékony interfész mögött lesz, így később SDL3-ra válthat a többi modul módosítása nélkül.

**Döntés (dokkolás):** a hivatalos ImGui.NET csomag nem tartalmazza a dokkolást, ezért a `Hexa.NET.ImGui` csomagra (MIT, Dear ImGui 1.92 docking-ág, `win-x64` és `linux-x64` natív `cimgui`) váltottunk. Az 1.92-es textúramodell miatt az SDL_Renderer backend `RendererHasTextures` módban működik: az atlaszt az ImGui igény szerint bővíti, ezért nincs kézi karaktertartomány (az ő és ű is így kerül be). Önálló OS-ablakok (`ViewportsEnable`) nincsenek bekapcsolva. A szöveget a `Txt` segédeken át írjuk ki, mert a csomag `Text` hívásai printf-formátumként kezelik a szöveget (egy `%` jel elveszne).

### Licencek és kereskedelmi felhasználás

A szoftver eladható: minden tervezett függőség megengedő licencű, és egyik sem kötelez a saját forráskód közzétételére. Feltétel, hogy a terjesztett csomagban legyen egy `THIRD-PARTY-NOTICES.txt` a licencszövegekkel.

| Komponens | Licenc | Kötelezettség |
| --- | --- | --- |
| SDL2 és [ppy.SDL2-CS](https://github.com/ppy/SDL2-CS) | zlib | A forrásban a licencmegjegyzés marad; a termékben elég a köszönetnyilvánítás |
| Dear ImGui és [Hexa.NET.ImGui](https://github.com/HexaEngine/Hexa.NET.ImGui) | MIT | A szerzői jogi és licencszöveg mellékelése |
| [StbImageWriteSharp](https://github.com/StbSharp/StbImageWriteSharp) | Public domain | Nincs |
| Noto Sans | SIL Open Font License 1.1 | A programmal együtt terjeszthető, önmagában nem adható el; a licencszöveget mellékelni kell |
| .NET futtatókörnyezet | MIT | A self-contained build miatt a licencszöveg mellékelése |

A Modelio GPL-es kódjából, ikonjaiból és nevéből semmit nem veszünk át. Az XMI nyílt OMG-szabvány, így a kompatibilitás licencet nem érint. Ha a projekt egyetemi kurzus keretében indult, érdemes ellenőrizni az egyetem szellemi tulajdonra vonatkozó szabályait. Ez az összefoglaló nem jogi tanács.

## Architektúra

Hat projektből álló, rétegzett felépítés, ahol a függőségek csak lefelé mutatnak. Az SDL2 és az ImGui kizárólag az App projektben jelenik meg, a többi projekt grafika nélkül fordítható és tesztelhető. (Minden projektnév `UmlTool.` előtaggal kezdődik.)

```
                  App
   SDL2 ablak és bemenet · ImGui panelek · vászon és eszközök
        │            │             │              │
   Rendering      Layout      Persistence    Interop.Xmi
   IDrawSurface   automatikus  .umlproj JSON  meglévő importerek
   jelölésrajzolók elrendezés  atomi mentés   mapper + exporter
   SVG / PNG      élútvonalazás
        │            │             │              │
                  Core
   UML modell · diagrammodell · parancsok és visszavonás · validáció
   nincs külső függősége, így grafika nélkül tesztelhető
```

Az App a középső rétegek mellett a Core-t is közvetlenül használja, mert a parancsokat ott futtatja.

**Főciklus (egy képkocka):**

1. `SDL_WaitEventTimeout` / `SDL_PollEvent`: az események továbbítása az ImGui bemenetére.
2. UI felépítése: menü, panelek, majd a vászon, ahol az aktív eszköz feldolgozza az egeret és a billentyűzetet.
3. Az eszközök `ICommand`-ot adnak a `CommandStack`-nek. Ez módosítja a modellt, és `ModelChanged` eseményt küld.
4. A vászon a jelölésrajzolókkal kirajzolja a diagramot az `ImGuiDrawSurface`-re.
5. Az `ImGui.Render()` után az SDL_Renderer backend kirajzolja a rajzolólistákat, majd `SDL_RenderPresent` következik vsync-kel.

**Lokalizáció:** a felhasználónak látható szövegek (menük, panelcímek, gombok, validációs üzenetek, állapotsor) kulcsokkal hivatkozottak: `Loc.T("menu.file")`. Az `UmlTool.Core` nem tartalmaz szöveget, csak üzenetkódokat (például a validáció `ValidationCode.EmptyName` értéket ad vissza), és az App fordítja le őket. A nyelvi csomag egy `{ "kulcs": "szöveg" }` JSON fájl (`Assets/Lang/<kód>.json`, a nyelv megjelenített nevével a fejlécben), amelyet a program a saját mappájából és a felhasználói `lang/` mappából is betölt. Hiányzó kulcsnál az angol szöveg, végső esetben maga a kulcs jelenik meg. Az ImGui azonnali módú, ezért a nyelvváltás újraindítás nélkül, azonnal érvényesül. A betűtípus-atlasz minden támogatott nyelv karaktereit tartalmazza (a Noto Sans Latin-tartománya elég hu/en-hez; más írásrendszerű nyelvhez külön betű kell). Az UML jelölések (például `«interface»`, `alt`, `opt`) nyelvfüggetlenek és nem fordítandók. A kiválasztott nyelv a felhasználói beállításokba kerül, a `.umlproj` fájl nem tartalmaz nyelvfüggő szöveget a modell elemein kívül.

**Szabályok:** a UI kód sosem írja közvetlenül a modellt, csak parancson keresztül. A Core nem tud a diagramok kirajzolásáról. Az Interop nem hivatkozik az App-ra. Minden I/O (mentés, import) a főszálon fut, mert egy laborméretű modell beolvasása elhanyagolható ideig tart.

## Adatmodell

A szemantikus modell (mi van a modellben) és a diagrammodell (mi hol látszik) külön válik. Ezért egy osztály több diagramon is megjelenhet, és a törlés lehet „csak a diagramról” vagy „a modellből” is, ahogy a Modelióban.

**Szemantikus modell (`UmlTool.Core.Model`):**

- `UmlModel`: a gyökér, egy `Dictionary<ElementId, UmlElement>` indexszel a gyors kereséshez.
- `UmlElement` (absztrakt): `Id`, `Name`, `Owner`. Az `Id` megtartja az eredeti `xmi:id`-t, így az XMI oda-vissza út veszteségmentes.
- Családok:
    - osztálydiagram: `UmlPackage`, `UmlClass`, `UmlInterface`, `UmlEnumeration`, `UmlProperty`, `UmlOperation`, `UmlAssociation` (végeken szerepnév, multiplicitás, navigálhatóság, láthatóság, minősítő), `UmlGeneralization`, `UmlInterfaceRealization`, `UmlDependency`; minden elemen `Stereotypes` lista
    - állapotgép: `UmlStateMachine`, `UmlRegion`, `UmlState`, `UmlPseudostate` (initial, choice, junction, fork, join, terminate, shallowHistory, deepHistory, entryPoint, exitPoint), `UmlSubmachineState`, `UmlTransition`
    - aktivitás: `UmlActivity`, `UmlActivityNode` altípusai (akció, hívás aktivitás, kezdő, végső, flow final, döntés/összevonás, fork/join, objektumcsomópont pinnel, esemény fogadása és küldése, időesemény), `UmlActivityEdge`, `UmlPartition`
    - szekvencia: `UmlInteraction`, `UmlLifeline`, `UmlMessage` (szinkron, aszinkron, válasz, belső, létrehozás, megszüntetés), `UmlCombinedFragment` (alt, opt, loop, par), `UmlOperand`
    - használati eset: `UmlActor`, `UmlUseCase`, `UmlSubject` (a rendszerhatár, amely a használati eseteket tartalmazza), `UmlInclude`, `UmlExtend`; az asszociáció és az általánosítás az osztálydiagramból újrahasznosul
- Az elemek közötti hivatkozás mindig `ElementId`, sosem közvetlen objektumreferencia. Ez egyszerűsíti a szerializálást és a visszavonást.

**Diagrammodell (`UmlTool.Core.Model`):**

- `Diagram`: `Id`, `Name`, `Kind` (Class, StateMachine, Activity, Sequence, UseCase), valamint a `Nodes` és `Edges` lista.
- `DiagramNode`: `ElementId`, `Position`, `Size` (világkoordinátában, float), `ZOrder`, `ParentNodeId` (beágyazott állapotokhoz és partíciókhoz).
- `DiagramEdge`: `ElementId`, `SourceNodeId`, `TargetNodeId`, `Waypoints`.
- A szekvenciadiagramnál a függőleges sorrend az üzenetek sorszámából adódik, nem szabad koordinátából.

**Változtatások (`UmlTool.Core.Commands`):** minden módosítás egy `ICommand` (`Execute` és `Undo`) objektum, amit a `CommandStack` futtat. Ide tartozik például az `AddElementCommand`, a `MoveNodesCommand`, a `SetPropertyCommand` és a `CompositeCommand`. A vászon húzás közben csak előnézetet mutat, a parancs az egérgomb felengedésekor jön létre, így egy húzás egy visszavonási lépés.

**A meglévő kód sorsa:** az `UmlDiagramModels.cs` osztályai az XMI szerkezetét követő import-DTO-k. Változatlanul maradnak az `UmlTool.Interop.Xmi` projektben, és egy új `XmiToCoreMapper` alakítja őket Core modellé. Így az importerek nem törnek el, a Core pedig független marad az XMI-től.

## Fájlformátumok és interoperabilitás

A munkafájl a saját `.umlproj` JSON, az XMI csak cserefájl. Ennek az az oka, hogy a Modelio XMI exportja nem tartalmaz elrendezési adatot (koordinátákat, méreteket), ezért az elrendezést csak a saját formátum tudja megőrizni.

| Formátum | Irány | Tartalom | Megjegyzés |
| --- | --- | --- | --- |
| `.umlproj` (JSON) | olvasás, írás | Szemantikus modell, diagramok, elrendezés, `formatVersion` mező | Atomi mentés; ember által olvasható, gitben jól diffelhető |
| `.xmi` / `.uml` | import | Eclipse UML2 3.0.0 névtér, XMI 2.1 (Modelio „Objing” exportáló) | A meglévő négy importerre épül, a használati esethez új `XmiUseCaseDiagramImporter` készül (várhatóan `uml:Actor`, `uml:UseCase`, `include`/`extend` gyerekelemek; mintafájllal ellenőrizendő); a diagramokat automatikus elrendezés helyezi el |
| `.xmi` | export | Ugyanaz a dialektus, az eredeti `xmi:id`-kkel | A Modelio importjával kell ellenőrizni |
| `.png` | export | Az aktív diagram 1× vagy 2× felbontásban | Dokumentációhoz, beadandóhoz |
| `.svg` | export | Az aktív diagram vektorosan | Ugyanazzal a jelölésrajzolóval készül, mint a vászon |

**Import folyamata:**

1. Beolvasás a meglévő `Xmi*Importer` osztályokkal DTO-kba.
2. `XmiToCoreMapper`: a DTO-kat Core elemekké alakítja, és feloldja az id-hivatkozásokat.
3. Minden állapotgéphez, aktivitáshoz és interakcióhoz egy diagram készül, a csomagokhoz pedig egy-egy osztálydiagram.
4. Az `UmlTool.Layout` elhelyezi a csomópontokat (rétegzett elrendezés), és egyenes vagy derékszögű éleket húz.

**Ismeretlen elemek:** amit az MVP nem ismer (például sztereotípusok vagy `eAnnotations`), azt nyers XML-ként megőrizzük az elemen, és exportkor változatlanul visszaírjuk. Így egy Modelio→mi→Modelio kör nem veszít adatot.

## Felhasználói felület és interakció

Egy ablak, négy panellel. Az elrendezés az `imgui.ini` fájlba mentődik, a felhasználói adatmappába (`%APPDATA%\UmlTool`, Linuxon `~/.config/UmlTool`), nem a munkamappába. A panelek dokkolhatók: egymáshoz és az ablakkerethez tapadnak, fülekbe rendezhetők és áthúzhatók. Az alapelrendezés: modellböngésző balra, vászon középen, tulajdonságok alul; a Nézet menü visszaállítja.

- **Menüsor:** Fájl (Új, Megnyitás, Mentés, XMI import/export, Kép export), Szerkesztés, Nézet, Diagram, Súgó.
- **Modellböngésző (balra):** a modell fája és a diagramok listája. Egy elem a fából a vászonra húzható.
- **Eszköztár (a vászon bal szélén):** az aktív diagramtípus elemei és kapcsolatai. Ha egy eszköz ki van választva, egy kattintás létrehozza az elemet, a kapcsolat pedig két elem között húzható.
- **Vászon (középen, fülekkel):** egy fül egy diagram.
- **Tulajdonságpanel (jobbra):** a kijelölt elem mezői, például név, láthatóság, típus, multiplicitás és guard. A tulajdonságok sorai szerkeszthetők.
- **Állapotsor:** nagyítás mértéke, kurzorpozíció, validációs figyelmeztetések száma.

**Vászoneszközök állapotgépe:** `Select` → `DragNodes` / `Resize` / `RubberBand`, valamint `PlaceNode`, `DrawEdge` és `EditLabel`. Egyszerre mindig egy eszköz aktív, az Esc pedig visszaállítja a `Select` eszközt.

| Művelet | Billentyű / egér |
| --- | --- |
| Visszavonás / újra | Ctrl+Z / Ctrl+Y |
| Mentés / megnyitás | Ctrl+S / Ctrl+O |
| Másolás / beillesztés / törlés a diagramról | Ctrl+C / Ctrl+V / Del |
| Törlés a modellből | Shift+Del |
| Címke szerkesztése | Dupla kattintás vagy F2 |
| Attribútum / művelet hozzáadása a kijelölt osztályhoz | Ctrl+Shift+A / Ctrl+Shift+O |
| Nagyítás | Ctrl+egérgörgő, Ctrl+plusz / Ctrl+mínusz |
| Pásztázás | Középső gomb, vagy Szóköz+húzás |
| Diagram kitöltése az ablakban | Ctrl+0 |

Az attribútumok és műveletek szövegesen is begépelhetők UML szintaxissal, például `- nev : String [0..1]` vagy `+ szamol(x : int) : double`. Egy kis parser bontja ezeket mezőkre, ami sokkal gyorsabb, mint a Modelio párbeszédablakai.

## Renderelés

A jelölésrajzolók (osztálydoboz, állapot, döntési rombusz, életvonal stb.) egy `IDrawSurface` interfészre rajzolnak, nem közvetlenül az ImGui-ra. Ugyanaz a kód rajzol a képernyőre, SVG-be és PNG-be.

- **`IDrawSurface`:** `Line`, `Polyline`, `Rect`, `RoundRect`, `Ellipse`, `Polygon`, `Text`, `MeasureText`, `PushClip`/`PopClip`. A koordináták világkoordinátában érkeznek, a felület maga végzi a transzformációt.
- **Megvalósítások:** `ImGuiDrawSurface` (képernyő, `ImDrawList`), `SvgDrawSurface` (szöveg) és `RasterDrawSurface`. Ez utóbbi egy SDL render targetre rajzol, majd `SDL_RenderReadPixels`-szel PNG-be ment.
- **Jelölésrajzolók:** diagramtípusonként egy `INotationRenderer` (`ClassNotation`, `StateNotation`, `ActivityNotation`, `SequenceNotation`). Feladatuk a csomópontok méretének kiszámítása (`Measure`) és kirajzolása.
- **Transzformáció:** `képernyő = (világ − eltolás) × nagyítás × DPI-skála`. A nagyítás a kurzor körül történik, a rács 8 egységes.
- **Éles szöveg:** a betűtípus több méretben kerül az atlaszba. Minden nagyításnál a legközelebbi méret rajzol, így a szöveg nem lesz homályos.
- **Találatvizsgálat:** fordított Z-sorrendben történik. A csomópontoknál a befoglaló téglalap számít, az éleknél a töröttvonaltól mért távolság (legfeljebb 5 képernyőpixel). Az élek és a fogópontok előnyt élveznek a dobozokkal szemben.
- **Élek:** alapértelmezésben egyenesek, amelyek a két doboz középpontját összekötő vonal és a dobozhatár metszéspontjánál kezdődnek. Töréspontok kézzel adhatók hozzá. Opcionálisan derékszögű útvonal is választható. A nyílhegyek (általánosítás, aggregáció, kompozíció, függőség) a jelölésrajzolóban vannak.
- **Tétlen állapot:** a főciklus `SDL_WaitEventTimeout`-tal vár, ha nincs esemény vagy animáció, így nem pörög a CPU. Ez a Modelio egyik gyakori panasza.

## Projekt- és mappastruktúra

Egy solution, hat termelési és egy tesztprojekt.

```
UML-Diagram-Draw-Tool/
├─ UmlTool.slnx
├─ Directory.Build.props        # net10.0, Nullable
├─ PLAN.md                      # ez a dokumentum
├─ src/
│  ├─ UmlTool.Core/             # modell, diagramok, parancsok, validáció (nincs függőség)
│  ├─ UmlTool.Interop.Xmi/      # meglévő importerek + mapper + exporter
│  ├─ UmlTool.Persistence/      # .umlproj JSON
│  ├─ UmlTool.Layout/           # automatikus elrendezés, élútvonalazás
│  ├─ UmlTool.Rendering/        # IDrawSurface, jelölésrajzolók, SVG/PNG export
│  └─ UmlTool.App/              # SDL2 platform, ImGui backend, panelek, eszközök
│     ├─ Platform/              # ImGuiSdlRenderer, ImGuiSdlInput, FontSetup
│     └─ Assets/                # NotoSans-Regular.ttf, ikonok, Lang/hu.json, Lang/en.json
├─ tests/
│  └─ UmlTool.Tests/            # xUnit: Core, Xmi round-trip, Persistence, Layout
├─ samples/                     # lab02_3.xmi, *base.xmi
└─ .github/workflows/build.yml  # Windows + Linux build, teszt, publish
```

**Natív függőségek:** az SDL2 és a cimgui natív könyvtárai a NuGet csomagok `runtimes/win-x64` és `runtimes/linux-x64` mappáiból jönnek. A `dotnet publish -r <rid> --self-contained` paranccsal ezek a futtatható fájl mellé kerülnek, így a felhasználónak semmit nem kell telepítenie. (Az 1. napon még ellenőrizendő, hogy a `ppy.SDL2-CS` csomag tartalmazza-e az SDL2 natív könyvtárat.)

## Ütemterv

Hét nap, négy fejlesztő, négy párhuzamos munkaszál. Az 1. nap délelőttjén közösen rögzítjük a szálak közötti interfészeket (`UmlModel`, `ICommand`, `IDrawSurface`, `INotationRenderer`, a mapper bemenete). Utána mindenki a saját szálán dolgozik, és minden nap végén PR-on keresztül a `main` ágra integrálunk, egy közös, kipróbálható mérföldkővel.

- **A – Platform és UI:** SDL2 ablak, ImGui backend, betűtípus és HiDPI, menü, modellböngésző, tulajdonságpanel, fájlböngésző, gyorsbillentyűk, lokalizációs réteg (`Loc`, nyelvi csomagok, nyelvválasztó a Nézet menüben).
- **B – Vászon és renderelés:** nézetablak, eszközök, találatvizsgálat, jelölésrajzolók, élek, SVG és PNG export.
- **C – Core és diagramszemantika:** modell, parancsok és visszavonás, validáció, UML-szintaxis parser, diagramtípusonkénti szabályok.
- **D – Interop, perzisztencia, layout és CI:** XMI mapper és export, `.umlproj`, automatikus elrendezés, round-trip tesztek, CI és kiadás.

| Nap | Közös mérföldkő (kész, ha…) | A – Platform és UI | B – Vászon és renderelés | C – Core és szemantika | D – Interop, layout, CI |
| --- | --- | --- | --- | --- | --- |
| 1. Hétfő, nov. 16. | Az ablak mindkét OS-en megnyílik, az ő/ű látszik, a CI zöld, az interfészek rögzítve | SDL2 ablak, ImGui backend, Noto Sans atlasz | `IDrawSurface`, nézetablak (nagyítás, pásztázás, rács) | Core modell váza, `ICommand`, `CommandStack` | Solution átszervezése, importerek áthelyezése, CI mátrix |
| 2. Kedd, nov. 17. | Dobozok létrehozhatók, mozgathatók és visszavonhatók; a `lab02_3.xmi` Core modellbe töltődik | Dokkolt panelek, menü, modellböngésző; `Loc` szolgáltatás és `hu`/`en` csomag, a meglévő szövegek kulcsokra cserélése | Kijelölés, mozgatás, átméretezés, keretes kijelölés, találatvizsgálat | Osztálydiagram-elemek és parancsaik, UML-szintaxis parser | `XmiToCoreMapper` (osztály), `.umlproj` mentés és betöltés |
| 3. Szerda, nov. 18. | Az osztálydiagram teljesen szerkeszthető; a `lab02_3.xmi` elrendezve megnyílik és menthető | Tulajdonságpanel, helyben szerkesztés, fájlböngésző, gyorsbillentyűk | `ClassNotation`, élek nyílhegyekkel, élrajzoló eszköz, töréspontok | Állapotgép- és aktivitásmodell, parancsok, validáció | Automatikus elrendezés, osztálydiagram XMI export, round-trip tesztek |
| 4. Csütörtök, nov. 19. | Az állapotgép- és aktivitásdiagram szerkeszthető; első sikeres visszaimport a Modelióba | Diagramtípusonkénti eszköztár, másolás és beillesztés, több fül | `StateNotation`, `ActivityNotation` (partíciók, beágyazás) | Szekvenciamodell, üzenetsorrend, kombinált fragmensek | Állapotgép- és aktivitás-mapper és -export, Modelio-próba |
| 5. Péntek, nov. 20. | A szekvenciadiagram szerkeszthető; mind a négy eredeti típus importálható és exportálható; a használati eset modell és parancsai kész | Automatikus mentés és helyreállítás, beállítások | `SequenceNotation`, derékszögű élútvonalazás | Szekvencia-parancsok (üzenet beszúrása, átrendezés), használati eset modell és parancsai (`UmlActor`, `UmlUseCase`, rendszerhatár, include/extend) | Szekvencia-mapper és -export, ismeretlen XML megőrzése, használati eset importer |
| 6. Szombat, nov. 21. | Működik a PNG és SVG export, és mind az öt diagramtípus szerkeszthető, importálható és exportálható; nap végén funkciózár | Exportpárbeszéd, HiDPI-finomítás, Wayland-teszt, használati eset eszköztár | `UseCaseNotation` (szereplő, használati eset ellipszis, rendszerhatár, include/extend nyíl), `SvgDrawSurface`, `RasterDrawSurface`, snapshot tesztek | Validációs panel, hibajavítás, a visszavonás lefedettségi tesztjei | Használati eset mapper és export, self-contained csomagolás, `xvfb` indulási teszt, 200 elemes teljesítményteszt |
| 7. Vasárnap, nov. 22. | `v0.1.0` kiadás Windowsra és Linuxra, közös hibavadászat az ellenőrzőlista szerint | UI-hibák, README és képernyőképek | Renderelési hibák | Modellhibák, Modelio oda-vissza teszt | Kiadás és kiadási jegyzet |

**Integráció és vágási sorrend:** minden PR-hoz egy másik szál fejlesztőjének jóváhagyása kell, és a `main` ágnak mindig fordulnia kell. Ha egy szál csúszik, először a derékszögű élútvonalazás esik ki, utána az automatikus mentés, végül a szekvenciadiagram szerkesztése (ilyenkor csak a megjelenítés marad). Az XMI oda-vissza út és az osztálydiagram nem vágható.

## Tárgyi jelölésrendszer és elfogadási tesztek

A jelölésrendszer forrása a tárgy előadásainak anyaga (EA02–EA07). A szerkesztőnek azt az elemkészletet kell tudnia, amelyet a tárgy tanít, ezért az alábbi lista az F2–F5 és F15 követelmények részletezése. Az „Alap” elemek a napi ütemterv szerint készülnek; a „Tárgyi bővítés” a tárgyban is szereplő, de ritkább elem, amely a 6. nap funkciózárja előtt kerül be, ha az alapok kész vannak.

| Diagram | Alap | Tárgyi bővítés |
| --- | --- | --- |
| Osztály (EA02–04) | osztály, interfész, felsorolás, absztrakt osztály, láthatóság, statikus tag, multiplicitás, szerepnév, navigálhatóság, kompozíció, aggregáció, általánosítás, függőség, sztereotípia | interfész-megvalósítás jelölése, minősített asszociáció (qualifier), függőség sztereotípiái (`«use»`, `«create»`, `«destroy»`) |
| Szekvencia (EA03–04) | életvonal, szinkron, aszinkron és válaszüzenet, végrehajtási sáv, alt, opt, loop | par, belső üzenet, létrehozás és megszüntetés |
| Aktivitás (EA05) | kezdő, végső, akció, vezérlési él guarddal, döntés/összevonás, fork/join, partíció | flow final, hívás aktivitás, objektumcsomópont és pin, esemény fogadása/küldése, időesemény |
| Állapotgép (EA05) | kezdő, végső, állapot, átmenet trigger/guard/akció, entry/do/exit, összetett állapot | terminate, régiók, fork/join, történet (H, H\*), alállapotgép, be- és kilépési pont |
| Használati eset (EA06) | rendszerhatár, szereplő, használati eset, asszociáció, általánosítás, include, extend | elsődleges/másodlagos szereplő, multiplicitás, kiterjesztési pont |

A tárgy szerint a Modelio nem támogatja a használati eset rendszerhatárát, az aktivitás kivételjelölését (villám) és az attribútum kezdőértékének megjelenítését. Ezek közül a rendszerhatár és a kezdőérték kötelező nálunk, mert ebben jobbak lehetünk a Modelio-nál.

**Elfogadási tesztek:** az előadások gyakorló feladataiból. Egy feladat akkor teljesül, ha a szerkesztőben végig megrajzolható, elmenthető, XMI-ként exportálható és visszaolvasható.

| Diagram | Feladat (előadás) |
| --- | --- |
| Használati eset | téli postás, koncertjegy-vásárlás, webshop (EA06–07); repülés rendszerhatárral, include, extend és kiterjesztési ponttal (EA06) |
| Osztály | tehén, könyv, háromszög/négyzet, újság (EA04); banki rendszer, könyvtár, űrhajók (EA02–04) |
| Szekvencia | `a1`/`a2` üzenetek (szinkron, aszinkron, létrehozás), telefonos ügyintézés alt/loop/opt/par blokkokkal (EA03–04) |
| Aktivitás | BKV jegyvásárlás partíciókkal és eseményekkel, a beteg király (fork/join, ciklus), postás–címzett (EA05–06) |
| Állapotgép | digitális óra, szerver (fork/join), `S` alállapotokkal és történettel, a programozó (EA05–06) |

## Tesztelés, build és CI

A nem grafikus rétegeket (Core, Interop, Persistence, Layout, Rendering) unit tesztek fedik, a grafikus réteget pedig kézi ellenőrzőlista mindkét OS-en.

- **Core:** minden parancs `Execute` → `Undo` → `Execute` után azonos állapotot ad; a modellből törlés eltávolítja a hozzá tartozó diagramelemeket és éleket.
- **XMI round-trip:** mind az öt `samples/*.xmi` esetén (a használati eset mintát egy Modelio exportból kell pótolni) az import → export → import ugyanazt a Core modellt adja (elemszám, id-k, nevek, hivatkozások).
- **Persistence:** egy `.umlproj` mentése és visszatöltése bitre azonos JSON-t ad, és a régebbi `formatVersion` értékű fájl is betölthető.
- **Rendering:** az `SvgDrawSurface` kimenetére snapshot tesztek készülnek diagramtípusonként; változás esetén diffet mutatnak.
- **Elfogadási tesztek:** az előző szakasz feladataiból készülnek mintamodellek; a tesztek ellenőrzik, hogy a modell felépíthető, mentés–betöltés és XMI import–export után azonos, és a validáció nem jelez hibát.
- **Layout:** az automatikus elrendezés után egyik csomópont sem fedi át a másikat.
- **Kézi ellenőrzőlista (7. nap):** Windows 11 és egy Linux disztribúció (X11 és Wayland), 100% és 150% skálázás, majd az exportált XMI importálása a Modelióba.

**CI (`.github/workflows/build.yml`):** egy `windows-latest` és `ubuntu-latest` mátrix futtatja a `dotnet build` és `dotnet test` parancsokat, majd `win-x64` és `linux-x64` self-contained publish-t készít, a kimenetet pedig artifactként menti. Egy tag (`v0.1.0`) GitHub Release-t készít a két ZIP-pel (a kiadási lépés a 6–7. napon készül el).

## Kockázatok és döntések

A legnagyobb kockázat az egy hét: a terv ezért az első három napon egy teljes, használható osztálydiagram-szerkesztőt épít, a többi diagramtípus erre rétegződik.

| Kockázat | Hatás | Kezelés |
| --- | --- | --- |
| A négy párhuzamos szál összeakad (ütköző módosítások, elcsúszott interfészek) | Integrációra megy el az idő | Interfészek rögzítése az 1. nap délelőttjén, napi PR-alapú integráció, szálankénti `CODEOWNERS` |
| A saját ImGui–SDL_Renderer backend hibás (vágás, textúra, HiDPI) | Az A szál 1. napja csúszik | Az ImGui hivatalos `imgui_impl_sdlrenderer2` backendjét portoljuk sorról sorra, nem a nulláról írjuk |
| Nincs használati eset minta XMI és importer, az ötödik típus az 5–6. napra szorul | A tárgy öt diagramjából egy hiányozna, az F15 nem teljesül | Egy Modelio export beszerzése már most (a tárgyból vagy egy saját rajzból); a modell egyszerű, és az asszociáció/általánosítás újrahasznosul; ha csúszik, a használati eset először csak szerkeszthető és `.umlproj`-ba menthető, az XMI-vel a 7. napon zárunk |
| A tárgyi elemkészlet nagyobb, mint amit egy hét alatt kényelmesen le lehet fedni | A ritkább elemek (történet, qualifier, pin, alállapotgép) kimaradnak | Az „Alap” és „Tárgyi bővítés” szétválasztása; a bővítés a funkciózár előtt, a megmaradt időben készül; a modell elemei eleve megvannak, így a hiányzó jelölés utólag is hozzáadható |
| A Modelio nem fogadja el az exportált XMI-t | Az F10 nem teljesül | Az eredeti `xmi:id`-k és az ismeretlen XML megőrzése; Modelio-próba már a 4. napon |
| Linuxon hiányzó rendszerkönyvtár vagy Wayland-hiba | A Linux-build nem indul | Mellékelt SDL2; tartalékként `SDL_VIDEODRIVER=x11` (az alkalmazásban `UMLTOOL_VIDEODRIVER`); CI-ban `xvfb` alatti indulási teszt |
| A `Hexa.NET.ImGui` kötés változhat | A frissítés API-törést okozhat | A verzió rögzített; az ImGui-hívások az `App` projektben vannak, így a csere egy helyre korlátozódik |
| Az automatikus elrendezés csúnya nagy importált diagramoknál | Rossz első benyomás | Egyszerű rétegzett elrendezés; a kézi igazítás a `.umlproj`-ban megmarad |

**Döntések (2026. nov. 15.):**

| Kérdés | Döntés |
| --- | --- |
| Csapatméret | 4 fejlesztő; az ütemterv négy párhuzamos szálra bontva |
| Modelio-kompatibilitás | Az „Objing 3.0.0” exportálóval készült XMI-k, vagyis a minta fájlok formátuma |
| macOS | Később; az MVP Windowsra és Linuxra készül. Az SDL2 és a Hexa.NET.ImGui macOS-t is támogat, csak a CI-t kell bővíteni |
| UI-réteg | Dear ImGui; kereskedelmi terjesztés is lehetséges (lásd: Licencek és kereskedelmi felhasználás) |
