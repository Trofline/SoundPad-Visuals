# Sound Overlay (SoundPad Visuals)

Ein kleines, immer sichtbares Overlay für [Soundpad](https://www.leppsoft.com/soundpad/): Es zeigt dir auf einen Blick,
**welcher Sound auf welcher Taste liegt**, ganz ohne Stream Deck.

## Download
**[SoundOverlay.exe herunterladen](https://github.com/Trofline/SoundPad-Visuals/releases/latest/download/SoundOverlay.exe)** (neueste Version, siehe auch [Releases](https://github.com/Trofline/SoundPad-Visuals/releases)).
Die Datei läuft ohne Installation und ohne extra .NET-Runtime. Ausgeblendet braucht das Overlay praktisch keinen Arbeitsspeicher, eingeblendet nur wenige MB.

## Was es kann
- **One-Click-Import aus Soundpad:** Starten, fertig. Das Overlay findet deine Soundpad-Liste
  (`%AppData%\Leppsoft\soundlist.spl`) automatisch und übernimmt Namen, Tastenkürzel (auch aus der Registry, wo neuere Soundpad-Versionen sie ablegen), Kategorien und Abspielzähler.
- **Live-Verbindung:** Läuft Soundpad, holt das Overlay die aktuelle Liste direkt über die Soundpad-Remote-Schnittstelle
  und aktualisiert sich von selbst, wenn du in Soundpad etwas änderst.
- **Klick = abspielen:** Ein Klick auf einen Sound spielt ihn in Soundpad ab, „Stopp“ beendet die Wiedergabe.
- **Suche:** Einfach lostippen. Gesucht wird in Name, Kategorie, Taste und Nummer. Pfeiltasten + Enter spielen ab.
- **Filter & Sortierung:** nur Sounds mit Taste, Favoriten, nach Name / meist gespielt / Taste, Gruppierung nach Kategorie.
- **Tasten im Overlay festlegen:** Rechtsklick → „Taste festlegen …“, Taste drücken, fertig. Die Taste spielt den Sound systemweit über Soundpad ab. Optional mit eigener Beschriftung (z. B. für Maustasten).
  Beschriftungen aus der alten Version werden beim ersten Start übernommen.
- **Favoriten**, Name kopieren, Datei im Explorer zeigen.
- **Ziffernblock-Steuerung fürs Zocken:** `Strg + Num 0` blendet das Overlay ein und aus. Solange es sichtbar ist,
  springen `Num 1`–`Num 9` zur jeweiligen Seite (Seite 1 = Sounds 1–10, …), ohne dass du aus dem Spiel tabben musst.
  Ist das Overlay ausgeblendet, funktioniert der Ziffernblock ganz normal.
- **Globale Tastenkürzel** (frei belegbar): Overlay ein/aus (Standard `Strg + Num 0`), Suchen (`Strg + Alt + F`), Sound stoppen.
- **Tray-Symbol**, Autostart mit Windows, ausgeblendet starten, Position fixieren, Deckkraft, Schriftgröße, kompakte Ansicht.
- Merkt sich Größe und Position und holt das Fenster zurück, falls der Monitor fehlt.
- **Zeigt, was gerade läuft:** Spielt Soundpad einen Sound, leuchtet er im Overlay kurz grün auf, und das Overlay springt auf seine Seite.
- **Neue Soundpad-Tasten per Klick:** Soundpad speichert Tasten erst beim Beenden. Mit der Einstellung „Beim Aktualisieren Soundpad neu starten“ startet `F5` bzw. der Aktualisieren-Knopf Soundpad kurz neu, danach sind die neuen Tasten da.
- **Sparsam beim Zocken:** Kein Dauer-Abfragen. Ausgeblendet ruht das Overlay komplett und gibt seinen Arbeitsspeicher an Windows zurück. Animationen sind kurz und lassen sich abschalten.

## Bedienung
| Aktion | So geht's |
| --- | --- |
| Sound abspielen | Klick oder Enter |
| Suchen | einfach tippen, Esc leert |
| Optionen für einen Sound | Rechtsklick |
| Neu laden | F5 oder ⟳ |
| Verschieben | Kopf- oder Fußzeile ziehen |
| Größe ändern | Ecke unten rechts ziehen |
| Ein-/Ausblenden | `Strg + Num 0` oder Tray |
| Ausblenden | Esc oder `–` |
| Seite 1–9 zeigen | `Num 1` … `Num 9` (nochmal = alle) |

## Selbst bauen
```
dotnet test Tests/SoundOverlay.Tests.csproj
dotnet publish "SoundPad Visuals/SoundPad Visuals.csproj" -c Release -r win-x64 --self-contained true -p:PublishSingleFile=true
```
Benötigt das .NET 10 SDK. Einstellungen liegen in `%AppData%\SoundOverlay\settings.json`.

## Hinweis
Sound Overlay ist ein unabhängiges Fan-Tool und steht in keiner Verbindung zu Leppsoft oder Soundpad.
Es liest nur Soundpads Liste und Einstellungen und nutzt die offizielle Remote-Schnittstelle, es verändert nichts an Soundpad.

## Lizenz
[MIT](LICENSE): frei nutzbar, veränderbar und weitergebbar, solange der Lizenzhinweis erhalten bleibt. Ohne Gewährleistung.
