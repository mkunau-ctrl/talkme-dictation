# TalkMe

Diktieren fÃ¼r Windows nach dem Prinzip von Wispr Flow: **Taste halten, sprechen, loslassen** â€“ der Text steht fertig geglÃ¤ttet dort, wo der Cursor ist.

- Spracherkennung per Cloud (Groq Whisper), automatischer RÃ¼ckfall auf ein lokales Modell (lÃ¤uft ohne Internet).
- KI-GlÃ¤ttung (Satzzeichen, Grammatik, FÃ¼llwÃ¶rter) Ã¼ber OpenRouter, in ca. 0,3 s.
- Lernt deinen Stil aus deinem eigenen Verlauf und schreibt FachwÃ¶rter richtig.
- â€žIch mÃ¶chte einen Prompt machen â€¦â€œ formt aus dem Gesagten einen ausfÃ¼hrlichen, gegliederten Prompt.
- Kein Textfeld im Fokus? Der Text liegt in der Zwischenablage (Strg+V).
- Sehr sparsam: ca. 60 MB RAM im Leerlauf, das lokale Modell wird nur im Notfall geladen.

Windows 10/11 (64 Bit). UnabhÃ¤ngiges Projekt, nicht mit Wispr verbunden.

## Mit deinem eigenen Claude installieren (empfohlen)

Du brauchst [Claude Code](https://claude.com/claude-code) und [Git](https://git-scm.com). Dann in einer PowerShell:

```powershell
git clone https://github.com/mkunau-ctrl/talkme-dictation.git
cd talkme-dictation
claude
```

und in Claude schreiben: **â€žInstalliere TalkMe fÃ¼r mich.â€œ** Claude liest `CLAUDE.md`, installiert fehlende Werkzeuge (.NET 8 SDK), fÃ¼hrt die Tests aus, baut TalkMe, installiert es und startet es. Deine SchlÃ¼ssel trÃ¤gst du selbst ein (siehe unten) â€“ gib sie nie im Chat weiter.

## Von Hand installieren

1. [.NET 8 SDK](https://dotnet.microsoft.com/download/dotnet/8.0) installieren.
2. Im Ordner `talkme`:
   ```powershell
   powershell -ExecutionPolicy Bypass -File scripts\build-release.ps1
   ```
3. `release\stage\Installieren.cmd` doppelklicken (installiert nach `%LOCALAPPDATA%\Programs\TalkMe`, keine Admin-Rechte).
4. Beim ersten Start lÃ¤dt TalkMe einmalig das lokale RÃ¼ckfall-Modell (~105 MB).

## SchlÃ¼ssel einrichten (Cloud + KI)

Ohne SchlÃ¼ssel arbeitet TalkMe rein lokal (ohne KI-GlÃ¤ttung). FÃ¼r die volle QualitÃ¤t zwei SchlÃ¼ssel als Benutzer-Umgebungsvariablen setzen â€“ **in PowerShell, nicht in Chats oder Dateien**:

```powershell
[Environment]::SetEnvironmentVariable('TALKME_GROQ_KEY', 'DEIN-GROQ-SCHLUESSEL', 'User')
[Environment]::SetEnvironmentVariable('TALKME_OPENROUTER_KEY', 'DEIN-OPENROUTER-SCHLUESSEL', 'User')
```

- Groq: <https://console.groq.com/keys> â†’ API-SchlÃ¼ssel (kostenloses Konto genÃ¼gt zum Start).
- OpenRouter: <https://openrouter.ai> â†’ SchlÃ¼ssel mit etwas Guthaben. Der Prompt-Modus nutzt ein Claude-Modell darÃ¼ber.

Danach TalkMe neu starten (beenden Ã¼ber das Tray-Symbol). Optional lassen sich Erkennung und KI in den Einstellungen (Doppelklick aufs Tray-Symbol) umschalten.

Kosten: grob 0,07 ct pro Minute Sprache plus Bruchteile eines Cents pro KI-GlÃ¤ttung; ein Prompt mit Claude kostet etwa 2â€“3 ct. Eine optionale KostenÃ¼bersicht fÃ¼r ein eigenes Dashboard ist Ã¼ber `TALKME_DASHBOARD_URL`, `TALKME_DASHBOARD_APIKEY`, `TALKME_DASHBOARD_TOKEN` mÃ¶glich (meldet nur Zahlen, nie Text oder Audio).

## Benutzen

- **Rechte Strg halten**, sprechen, loslassen. Zweimal kurz tippen = freihÃ¤ndig (nochmal drÃ¼cken = fertig, Esc = abbrechen).
- â€žneue Zeileâ€œ / â€žneuer Absatzâ€œ fÃ¼r UmbrÃ¼che.
- Einstellungen: Doppelklick auf das Tray-Symbol (Taste, Mikrofon, WÃ¶rterbuch, Verlauf, Autostart).
- Deinstallieren: `Deinstallieren.cmd`.

## Datenschutz

Im Cloud-Modus verlÃ¤sst das Audio den Rechner Richtung Groq, der erkannte Text Richtung OpenRouter (Anbieter ohne Datenspeicherung, â€žZero Data Retentionâ€œ, wird erzwungen). Es gibt keine eigenen Server und keine Telemetrie. SchlÃ¼ssel liegen nur in deinen Umgebungsvariablen, Einstellungen und Verlauf unter `%APPDATA%\TalkMe`. Wer nichts versenden will, setzt die Erkennung auf â€žLokalâ€œ und schaltet die KI aus.

## Entwickeln

```powershell
dotnet test -c Release
```

C#/.NET 8, WinForms, [sherpa-onnx](https://github.com/k2-fsa/sherpa-onnx) fÃ¼r das lokale Modell. Projekte: `TalkMe.Core` (Logik), `TalkMe.Asr` (lokale Erkennung), `TalkMe.Polish` (Cloud/KI), `TalkMe.App` (OberflÃ¤che).

Lizenz: MIT.
