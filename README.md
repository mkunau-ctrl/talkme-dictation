# TalkMe

Diktieren für Windows nach dem Prinzip von Wispr Flow: **Taste halten, sprechen, loslassen** – der Text steht fertig geglättet dort, wo der Cursor ist.

- Spracherkennung per Cloud (Groq Whisper), automatischer Rückfall auf ein lokales Modell (läuft ohne Internet).
- KI-Glättung (Satzzeichen, Grammatik, Füllwörter) über OpenRouter, in ca. 0,3–1 s. Gesamtwartezeit nach dem Loslassen meist 1–2,5 s.
- Lernt deinen Stil aus deinem eigenen Verlauf und schreibt Fachwörter richtig.
- „Ich möchte einen Prompt machen …“ formt aus dem Gesagten einen ausführlichen, gegliederten Prompt.
- Kein Textfeld im Fokus? Der Text liegt in der Zwischenablage (Strg+V).
- Sehr sparsam: ca. 60 MB RAM im Leerlauf, das lokale Modell wird nur im Notfall geladen.

Windows 10/11 (64 Bit). Unabhängiges Projekt, nicht mit Wispr verbunden.

Nutzt du TalkMe über den Zugang von jemand anderem (Team)? Dann gilt [ANLEITUNG-TEAM.md](ANLEITUNG-TEAM.md).

## Mit deinem eigenen Claude installieren (empfohlen)

Du brauchst [Claude Code](https://claude.com/claude-code) und [Git](https://git-scm.com). Dann in einer PowerShell:

```powershell
git clone https://github.com/mkunau-ctrl/talkme-dictation.git
cd talkme-dictation
claude
```

und in Claude schreiben: **„Installiere TalkMe für mich.“** Claude liest `CLAUDE.md`, installiert fehlende Werkzeuge (.NET 8 SDK), führt die Tests aus, baut TalkMe, installiert es und startet es. Deine Schlüssel trägst du selbst ein (siehe unten) – gib sie nie im Chat weiter.

## Von Hand installieren

1. [.NET 8 SDK](https://dotnet.microsoft.com/download/dotnet/8.0) installieren.
2. Im Ordner `talkme`:
   ```powershell
   powershell -ExecutionPolicy Bypass -File scripts\build-release.ps1
   ```
3. `release\stage\Installieren.cmd` doppelklicken (installiert nach `%LOCALAPPDATA%\Programs\TalkMe`, keine Admin-Rechte).
4. Beim ersten Start lädt TalkMe einmalig das lokale Rückfall-Modell (~105 MB).

## Schlüssel einrichten (Cloud + KI)

Ohne Schlüssel arbeitet TalkMe rein lokal (ohne KI-Glättung). Für die volle Qualität zwei Schlüssel als Benutzer-Umgebungsvariablen setzen – **in PowerShell, nicht in Chats oder Dateien**:

```powershell
[Environment]::SetEnvironmentVariable('TALKME_GROQ_KEY', 'DEIN-GROQ-SCHLUESSEL', 'User')
[Environment]::SetEnvironmentVariable('TALKME_OPENROUTER_KEY', 'DEIN-OPENROUTER-SCHLUESSEL', 'User')
```

- Groq: <https://console.groq.com/keys> → API-Schlüssel (kostenloses Konto genügt zum Start).
- OpenRouter: <https://openrouter.ai> → Schlüssel mit etwas Guthaben. Der Prompt-Modus nutzt ein Claude-Modell darüber.

Groq-Gratis-Tarif (ohne Zahlungsmethode, Stand Dezember 2026): für `whisper-large-v3-turbo` 20 Anfragen pro Minute, 2000 pro Tag, 7200 Audiosekunden pro Stunde und 28800 pro Tag (8 Stunden Sprache). Das reicht für normales Diktieren. Bei Überschreitung fällt TalkMe automatisch auf die lokale Erkennung zurück. Aktuelle Werte: <https://console.groq.com/settings/limits>.

Danach TalkMe neu starten (beenden über das Tray-Symbol). Optional lassen sich Erkennung und KI in den Einstellungen (Doppelklick aufs Tray-Symbol) umschalten.

Kosten: grob 0,07 ct pro Minute Sprache plus Bruchteile eines Cents pro KI-Glättung; ein Prompt mit Claude kostet etwa 2–3 ct. Eine optionale Kostenübersicht für ein eigenes Dashboard ist über `TALKME_DASHBOARD_URL`, `TALKME_DASHBOARD_APIKEY`, `TALKME_DASHBOARD_TOKEN` möglich (meldet nur Zahlen, nie Text oder Audio).

## Benutzen

- **Rechte Strg halten**, sprechen, loslassen. Zweimal kurz tippen = freihändig (nochmal drücken = fertig, Esc = abbrechen).
- „neue Zeile“ / „neuer Absatz“ für Umbrüche.
- Einstellungen: Doppelklick auf das Tray-Symbol (Taste, Mikrofon, Wörterbuch, Verlauf, Autostart).
- Deinstallieren: `Deinstallieren.cmd`.

## Datenschutz

Im Cloud-Modus verlässt das Audio den Rechner Richtung Groq, der erkannte Text Richtung OpenRouter (Anbieter ohne Datenspeicherung, „Zero Data Retention“, wird erzwungen). Es gibt keine eigenen Server und keine Telemetrie. Schlüssel liegen nur in deinen Umgebungsvariablen, Einstellungen und Verlauf unter `%APPDATA%\TalkMe`. Wer nichts versenden will, setzt die Erkennung auf „Lokal“ und schaltet die KI aus.

## Entwickeln

```powershell
dotnet test -c Release
```

C#/.NET 8, WinForms, [sherpa-onnx](https://github.com/k2-fsa/sherpa-onnx) für das lokale Modell. Projekte: `TalkMe.Core` (Logik), `TalkMe.Asr` (lokale Erkennung), `TalkMe.Polish` (Cloud/KI), `TalkMe.App` (Oberfläche).

Lizenz: MIT.
