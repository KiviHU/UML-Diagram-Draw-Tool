# Kiadás előtti kézi ellenőrzőlista (v0.1.0)

A grafikus réteget nem fedik unit tesztek, ezért kiadás előtt végig kell menni ezen a listán. A csomagolt (ZIP-ből kibontott)
alkalmazással kell ellenőrizni, nem a fejlesztői buildel. Minden pontnál jelöld, melyik rendszeren futott le.

Rendszerek: [ ] Windows 11 · [ ] Linux X11 · [ ] Linux Wayland · [ ] 100% skálázás · [ ] 150% skálázás

## 1. Csomag

- [ ] A ZIP kibontva indul, .NET telepítése nélkül is (tiszta gépen vagy tiszta felhasználóval).
- [ ] A csomagban ott van a `THIRD-PARTY-NOTICES.txt` és az `Assets` mappa (`NotoSans-Regular.ttf`, `lucide.ttf`, `Lang`).
- [ ] `UmlTool --smoke` 0-val lép ki.
- [ ] Az ablak címe és ikonja helyes; a fájlkezelőben és a tálcán is az alkalmazás ikonja látszik.
- [ ] Parancssorból megnyitás: `UmlTool fajl.umlproj` és `UmlTool fajl.xmi`.
- [ ] Az elrendezés (`imgui.ini`) a felhasználói adatmappába kerül (`%APPDATA%\UmlTool` / `~/.config/UmlTool`), nem a munkamappába.
- [ ] Telepítő: a Windows- és a Linux-telepítő is felmásolja a fájlokat, létrehozza a parancsikont, és az eltávolítás mindent töröl.

## 2. Felület

- [ ] Az ő és ű betűk látszanak (menü, tulajdonságok, vászon); az ikonok helyén nincs üres négyzet.
- [ ] Panelek dokkolása, fülekbe rendezése; Nézet → elrendezés visszaállítása; újraindítás után az elrendezés megmarad.
- [ ] Nyelvváltás (magyar/angol) és téma (Világos, Sötét, Rajzlap, Neon) azonnal érvényesül, és megmarad újraindítás után.
- [ ] Fájlválasztó: megnyitás, mentés, import, export (Windows: natív párbeszéd; Linux: portál vagy `zenity`/`kdialog`).
- [ ] 150%-os skálázásnál a szöveg és a vászon éles, az egérpozíció egyezik a rajzzal.
- [ ] Waylanden nincs hibás megjelenítés (különben `UMLTOOL_VIDEODRIVER=x11`).

## 3. Diagramtípusonként (új diagram → felvétel → kapcsolat → szerkesztés → visszavonás)

- [ ] **Osztály:** osztály, interfész, felsorolás, csomag; asszociáció, aggregáció, kompozíció, általánosítás, megvalósítás, függőség; tagok szerkesztése.
- [ ] **Állapotgép:** állapot, összetett állapot régiókkal, pszeudoállapotok, átmenet `trigger [guard] / effect`; tiltott átmenetek (végállapotból ki, kezdőállapotba be) elutasítva.
- [ ] **Aktivitás:** akció, döntés, fork/join, objektum, partíciók, megszakítható régió és megszakító él.
- [ ] **Szekvencia:** életvonal, szinkron hívás válasszal, aszinkron, létrehozás, megszüntetés, aktivációs sáv, alt/opt/loop/par; üzenet áthúzása másik sorba.
- [ ] **Használati eset:** szereplő, használati eset, rendszerhatár, asszociáció, általánosítás, include, extend.
- [ ] Jegyzet és megszorítás felvétele, jegyzetkapcsolat bármely elemhez.
- [ ] Ctrl+Z / Ctrl+Y minden fenti műveletre; Ctrl+C / X / V; Ctrl+L automatikus elrendezés.

## 4. Fájlok

- [ ] Mentés és megnyitás (`.umlproj`): mind az öt diagramtípus, több diagram fülekkel, pozíciók és töréspontok megmaradnak.
- [ ] PNG és SVG export: világos háttér alapból, az aktuális témával a beállítás után; az SVG böngészőben megnyílik.
- [ ] XMI export, majd **visszaimport a Modelióba** mind az öt diagramtípusra (név, kapcsolatok, multiplicitás, irányok).
- [ ] A `samples/*.xmi` fájlok megnyílnak, az elrendezés olvasható; az ismeretlen elemekről figyelmeztetés van.
- [ ] Modelióból exportált XMI importja, majd újra export: a modell nem sérül.

## 5. Biztonság

- [ ] Automatikus mentés: az alkalmazás kilövése (`kill -9` / Feladatkezelő) után az újraindítás felkínálja a helyreállítást.
- [ ] Mentetlen változtatásnál az új projekt, a megnyitás és a kilépés megerősítést kér.
- [ ] Sérült `.umlproj` és üres vagy hibás XMI: hibaüzenet, nincs összeomlás.

## 6. Kiadás

- [ ] A CI zöld mindkét rendszeren (build, teszt, `--smoke`), a `UmlTool-win-x64.zip` és a `UmlTool-linux-x64.zip` elkészült.
- [ ] A `v0.1.0` címke a kiadási ágra mutat, a GitHub Release mindkét ZIP-et tartalmazza.
- [ ] A README futtatási leírása egyezik a valósággal (a telepítő és az ikon is szerepel benne).
- [ ] Ismert hibák és korlátok a kiadási jegyzetben.
