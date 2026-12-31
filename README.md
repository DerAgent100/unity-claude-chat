# Claude Code Chat für Unity

Mit Claude Code direkt im Unity-Editor chatten. **Inoffizielles Tool**, nicht von Anthropic oder Unity. / Chat with Claude Code inside the Unity editor. **Unofficial**, not affiliated with Anthropic or Unity. ([English below](#english))

## Voraussetzungen

- Unity 2022.3 oder neuer (getestet: 2022.3.22f1 und 7000.0.0b2, Windows 11)
- [Claude Code](https://code.claude.com/docs) installiert und angemeldet (getestet: 2.1.325)

Deine Nachrichten zählen wie im Terminal auf dein Abo bzw. deine API-Abrechnung.

## Installation

**VRChat Creator Companion:** [Seite öffnen](https://deragent100.github.io/unity-claude-chat/) und auf „Zu VCC hinzufügen“ klicken, oder in VCC unter *Settings → Packages → Add Repository* diese Adresse eintragen:

```
https://deragent100.github.io/unity-claude-chat/index.json
```

Danach beim Projekt das Paket **Claude Code Chat** hinzufügen.

**Ohne VCC:** *Window → Package Manager → + → Add package from git URL*:

```
https://github.com/DerAgent100/unity-claude-chat.git
```

## Benutzung

Fenster öffnen: **Window → Claude Chat**

- **Enter** sendet, **Umschalt+Enter** macht eine neue Zeile.
- Der Titel oben öffnet alle Claude-Code-Chats deines Computers, nach Ordnern sortiert, mit Suche.
- **+ Anhängen:** ausgewähltes Objekt oder Skript, Konsolenfehler, Bild, Screenshot.
- Einstellungen: **Edit → Preferences → Claude Chat** (Sprache, Modell, Anmeldung, Pfad, Schrift, Verbindungstest).

Claude kann die Szene lesen und, nach deiner Erlaubnis, Objekte anlegen, ändern, löschen und die Szene speichern. Änderungen an Objekten lassen sich mit Strg+Z zurücknehmen, Speichern und Dateiänderungen nicht. Nutze Git.

## Sicherheit und Grenzen

- Die Abfrage „Erlauben / Ablehnen“ erscheint dort, wo auch Claude Code fragen würde. Lesen ist ohne Abfrage möglich. **Erlaubnisregeln in deinen Claude-Einstellungen gelten auch hier** und überspringen die Abfrage.
- Bringt ein Ordner eigene Claude-Einstellungen mit (`.claude`, `.mcp.json`), fragt das Fenster vor dem ersten Start, ob du ihm vertraust.
- Während Claude antwortet, lädt Unity geänderte Skripte erst nach Ende der Antwort neu.
- Screenshots zeigen die Kamera ohne Overlay-UI.
- Sehr große Chats werden nur mit ihrem letzten Teil angezeigt.
- Schlägt die Anmeldung fehl (401), probiere in den Einstellungen die andere Option bei „Anmeldung“.
- macOS und Linux sind nicht getestet.

## Entwickeln

```
dotnet test dev~/CoreTests.csproj
```

Die Unity-Tests laufen über den Test Runner (Paket unter `testables` eintragen).

## English

Requirements: Unity 2022.3+, Claude Code installed and signed in. Install through the VRChat Creator Companion with `https://deragent100.github.io/unity-claude-chat/index.json`, or via *Package Manager → Add package from git URL*. Open **Window → Claude Chat**. Switch the language under **Preferences → Claude Chat**. Claude asks before changing files or the scene; permission rules in your Claude settings also apply here. Not tested on macOS or Linux.

## Lizenz

MIT
