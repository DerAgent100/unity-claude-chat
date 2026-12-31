# Entwurf: Chat mit Claude Code in Unity

**Ziel:** Im Unity-Editor mit Claude Code chatten. Zum Teilen, installierbar über den VRChat Creator Companion (VCC).

**Unity:** 2022.3.22f1 und 7000.0.0b2. Nur Editor-Code.

**Funktionen:** Live-Antworten, neuer Chat, Stopp, Erlauben/Ablehnen, alle Chats des PCs (Rückfrage vor dem Schreiben in fremden Ordnern), Anhänge (Konsole, Objekte, Skripte, Bilder, Screenshots), Szenensteuerung, Deutsch/Englisch.

**Design:** Schmales, andockbares Fenster. Chat-Auswahl nach Ordnern mit Suche und Textvorschau. Einstellungen in den Unity Preferences.

**Wege:** (1) `claude` direkt mit stream-json starten, gewählt: nutzt Anmeldung und Verlauf. (2) Zwischenprogramm mit Agent SDK: zusätzliche Installation. (3) Claude-API: Kosten, Werkzeuge selbst bauen.

**Probelauf (Claude Code 2.1.325):** `--permission-prompt-tool stdio` liefert `can_use_tool`-Anfragen; MCP-Server vom Typ `sdk` laufen über dieselbe Leitung, kein Port nötig.

**Bauplan:** Core (ohne Unity, mit `dotnet test`): Protokoll, Sitzung, MCP, Chatverlauf. Unity: Fenster, Einstellungen, Anhänge, Szenenwerkzeuge. Während einer Antwort ist das Neuladen der Skripte gesperrt.
