# TalkMe – Anleitung für Claude (Installation und Pflege)

TalkMe ist eine Windows-Diktier-App (C#/.NET 8). Sprich Deutsch.

## Fall A: „Installiere TalkMe“ mit Link zum Repo (Normalfall, schnell, kein .NET nötig)

Der Nutzer will nur die fertige App. Mache alles selbst, außer den Schlüsseln:

1. **Prüfen:** Windows 10/11 x64.
2. **Neueste Version holen** (PowerShell, in einen neuen leeren Ordner im Temp-Verzeichnis, nicht im Repo):
   ```powershell
   $d = Join-Path $env:TEMP 'talkme-install'; Remove-Item $d -Recurse -Force -ErrorAction SilentlyContinue; New-Item -ItemType Directory $d | Out-Null
   $rel = Invoke-RestMethod 'https://api.github.com/repos/mkunau-ctrl/talkme-dictation/releases/latest'
   $asset = $rel.assets | Where-Object name -like 'TalkMe-*.zip' | Select-Object -First 1
   Invoke-WebRequest $asset.browser_download_url -OutFile (Join-Path $d $asset.name)
   Expand-Archive (Join-Path $d $asset.name) -DestinationPath (Join-Path $d 'x')
   ```
   Sage dem Nutzer vorher, was du herunterlädst (Name, ca. 77 MB, von GitHub).
3. **Installieren:** `powershell -NoProfile -ExecutionPolicy Bypass -File "$d\x\install.ps1"`. Installiert nach `%LOCALAPPDATA%\Programs\TalkMe`, ohne Admin-Rechte, und startet TalkMe.
4. **Schlüssel – das macht der Nutzer selbst:** Sage ihm, er soll `Schluessel-setzen.cmd` aus dem entpackten Ordner (`%TEMP%\talkme-install\x`) doppelklicken und dort die zwei Schlüssel einfügen, die er persönlich vom Einrichter bekommen hat (Groq `gsk_…`, OpenRouter `sk-or-…`). **Frage nie nach den Schlüsseln, nimm sie nie im Chat entgegen, schreibe sie nie in Dateien, Logs oder Befehle.** Das Skript speichert sie als Benutzer-Umgebungsvariablen und startet TalkMe neu.
5. **Prüfen:** Prozess `TalkMe.App` läuft; `%APPDATA%\TalkMe\talkme.log` zeigt nach dem ersten Diktat „Cloud-Erkennung ok“. Dem Nutzer sagen: rechte Strg halten, sprechen, loslassen.

## Fall B: Selbst bauen (Entwickler)

1. `dotnet --list-sdks` muss 8.x zeigen, sonst `winget install Microsoft.DotNet.SDK.8`.
2. `dotnet test -c Release` – alles muss grün sein.
3. `powershell -NoProfile -ExecutionPolicy Bypass -File scripts\build-release.ps1` (erzeugt `release\TalkMe-<Version>.zip` und `release\stage\`).
4. `powershell -NoProfile -ExecutionPolicy Bypass -File release\stage\install.ps1`, danach wie Fall A ab Schritt 4.

## Regeln für Änderungen

- Vor jeder Änderung `dotnet test -c Release`, danach wieder.
- Schlüssel, Verlauf (`history.json`) und Einstellungen des Nutzers nie committen oder loggen. Erkannter Text gehört nicht ins Log.
- Neue Version = `<Version>` in `src/TalkMe.App/TalkMe.App.csproj` erhöhen, dann Fall B Schritt 3–4.
- Struktur: `src/TalkMe.Core` Logik und Einstellungen, `src/TalkMe.Asr` lokale Erkennung, `src/TalkMe.Polish` Cloud-Erkennung und KI (OpenRouter), `src/TalkMe.App` Oberfläche und Tray, `tests` xunit. Stand und Entscheidungen: `STAND.md`.
