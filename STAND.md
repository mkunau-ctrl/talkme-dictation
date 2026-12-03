# TalkMe – Stand und Übergabe (für andere KI-Assistenten oder Entwickler)

Stand: 2026-12-03, Version 0.4.13. Wer hier mit ChatGPT, Claude oder anderen Werkzeugen weiterarbeitet: erst diese Datei, dann `CLAUDE.md` und `README.md` lesen.

## Ablauf eines Diktats

1. Rechte Strg halten → Aufnahme (`Recorder`), Audio liegt im RAM (`CloudRecording`) und als Sicherung auf der Platte (`AudioArchive`).
2. Loslassen → Cloud-Erkennung: Groq Whisper large-v3-turbo (`GroqAsr`, `AsrFlow.RecognizeAsync`). ElevenLabs/OpenAI sind wählbar.
3. Fällt die Cloud aus oder ist zu langsam → lokales Modell (sherpa-onnx, `LiveSession`) erkennt aus dem gespeicherten Audio; das Modell wird erst dann geladen (spart ca. 1 GB RAM).
4. KI-Glättung über OpenRouter (`DeepSeekPolisher`, Modell `deepseek/deepseek-v4.1-flash-1017`, Zero Data Retention, Routing nach Latenz, bevorzugt Sail Research (billigster, ca. 1-2 s), dann Cohere wegen des Preisziels von ca. 10 ct/Tag bei 14 h Sprechzeit; gemessen 0,9 s bzw. 0,66 s, Doubleword w�re 0,4 s aber ca. doppelt so teuer), Stil-Beispiele aus dem eigenen Verlauf (`StyleMemory`), Fehler/Zeitlimit → Regel-Glättung (`PolishPipeline`).
5. Sagt der Nutzer „ich möchte einen Prompt machen …“ und ist die Glättung auf „KI“, formuliert ein Claude-Modell über OpenRouter einen ausführlichen Prompt (`OpenRouterPromptBuilder`), sonst gliedert `PromptStructurer` offline.
6. Einfügen am Cursor (`Inserter`); gibt es kein Textfeld, bleibt der Text in der Zwischenablage.

## Messwerte (Dezember 2026, Groq + OpenRouter)

- Groq-Erkennung 0,6–0,8 s, KI-Glättung 0,3–1,3 s, Gesamtwartezeit nach dem Loslassen 1–2,5 s.
- Vorher (Preis-Routing bei OpenRouter): KI 2–5 s. Umstellung auf `sort=latency` brachte ca. 0,3 s.
- RAM nach dem Start ca. 60 MB (vorher ca. 1 GB, weil das lokale Modell mitlief).
- Groq-Gratis-Tarif: 20 Anfragen/min, 2000/Tag, 7200 Audiosekunden/Stunde, 28800/Tag.

## Entscheidungen

- Keine Schlüssel in Dateien oder Logs: nur Benutzer-Umgebungsvariablen (`TALKME_GROQ_KEY`, `TALKME_OPENROUTER_KEY`, optional `TALKME_ELEVENLABS_KEY`).
- Datenschutz-Tor: Online-Prompt-Modus nur bei Glättung „KI“; bei „Regeln“/„Aus“ verlässt kein Text den PC.
- Ein Diktat geht nie verloren: jeder Cloud-/KI-Fehler führt zu lokaler Erkennung bzw. Regel-Glättung; Aufnahme bleibt gesichert.
- Optionale Kostenmeldung an ein eigenes Dashboard über `TALKME_DASHBOARD_URL/APIKEY/TOKEN` (nur Zahlen).

## Offen / Ideen

- Echte PNG-Icons und Code-Signierung (SmartScreen-Warnung beim Installieren).
- Streaming-Erkennung statt Erkennung nach dem Loslassen (würde die Wartezeit weiter senken).
- Verbindungen werden beim Aufnahmestart vorgewärmt; Wirkung noch nicht im Log ausgewertet.

## Arbeitsregeln

`dotnet test -c Release` vor und nach jeder Änderung (aktuell 305 Tests grün). Version in `src/TalkMe.App/TalkMe.App.csproj` erhöhen, dann `scripts\build-release.ps1` und `release\stage\install.ps1`.
