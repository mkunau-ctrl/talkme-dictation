# TalkMe – Anleitung für Claude (Installation und Pflege)

TalkMe ist eine Windows-Diktier-App (C#/.NET 8). Wenn der Nutzer sagt „Installiere TalkMe“, gehe so vor. Sprich Deutsch.

## Installation

1. **Voraussetzungen prüfen:** Windows 10/11 x64. `dotnet --list-sdks` muss eine 8.x-Version zeigen. Falls nicht: dem Nutzer sagen, dass du das .NET 8 SDK installierst, und `winget install Microsoft.DotNet.SDK.8` ausführen (oder den Nutzer es von https://dotnet.microsoft.com/download/dotnet/8.0 holen lassen).
2. **Tests:** `dotnet test -c Release` – alles muss grün sein, sonst Ursache melden und nicht weitermachen.
3. **Bauen:** `powershell -NoProfile -ExecutionPolicy Bypass -File scripts\build-release.ps1` (erzeugt `release\TalkMe-<Version>.zip` und `release\stage\`).
4. **Installieren:** `powershell -NoProfile -ExecutionPolicy Bypass -File release\stage\install.ps1`. Installiert nach `%LOCALAPPDATA%\Programs\TalkMe`, ohne Admin-Rechte. Läuft TalkMe danach nicht (Prozess `TalkMe.App`), `%LOCALAPPDATA%\Programs\TalkMe\TalkMe.App.exe` starten.
5. **Schlüssel:** Erkläre dem Nutzer, dass für Cloud-Erkennung (`TALKME_GROQ_KEY`) und KI-Glättung (`TALKME_OPENROUTER_KEY`) zwei Schlüssel nötig sind (siehe README). **Frage nie nach Schlüsseln im Chat, schreibe sie nie in Dateien, Logs oder Commits.** Der Nutzer setzt sie selbst per `[Environment]::SetEnvironmentVariable(..., 'User')` in seiner PowerShell. Danach TalkMe beenden und neu starten (Umgebungsvariablen werden nur beim Start gelesen).
6. **Prüfen:** Prozess läuft, `%APPDATA%\TalkMe\talkme.log` zeigt keinen Fehler. Dem Nutzer sagen: rechte Strg halten, sprechen, loslassen.

## Regeln für Änderungen

- Vor jeder Änderung `dotnet test -c Release`, danach wieder.
- Schlüssel, Verlauf (`history.json`) und Einstellungen des Nutzers nie committen oder loggen. Erkannter Text gehört nicht ins Log.
- Neue Version = `<Version>` in `src/TalkMe.App/TalkMe.App.csproj` erhöhen, dann Schritt 3–4.
- Struktur: `src/TalkMe.Core` Logik und Einstellungen, `src/TalkMe.Asr` lokale Erkennung, `src/TalkMe.Polish` Cloud-Erkennung und KI (OpenRouter), `src/TalkMe.App` Oberfläche und Tray, `tests` xunit.
