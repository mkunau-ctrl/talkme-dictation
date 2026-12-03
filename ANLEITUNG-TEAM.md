# TalkMe für das Team – Installation in 5 Minuten

Für alle, die TalkMe über den gemeinsamen Zugang des Einrichters nutzen. Die Kosten laufen über seine Schlüssel.

## Am einfachsten: Claude macht alles

Öffne Claude Code (oder Claude im Chat mit Computer-Zugriff) und schreibe:

> Installiere TalkMe für mich: https://github.com/mkunau-ctrl/talkme-dictation

Claude lädt die fertige Version herunter, installiert sie und sagt dir dann, was du noch selbst tun musst: **die zwei Schlüssel eintragen** (Schritt 3 unten). Die Schlüssel bekommst du persönlich vom Einrichter. Gib sie nie im Chat an Claude weiter, tippe sie nur in das Fenster von `Schluessel-setzen.cmd`.

## Von Hand

1. Auf **https://github.com/mkunau-ctrl/talkme-dictation/releases** die neueste `TalkMe-x.y.z.zip` herunterladen und entpacken (Rechtsklick → Alle extrahieren).
2. **`Installieren.cmd`** doppelklicken. Bei der SmartScreen-Warnung: „Weitere Informationen“ → „Trotzdem ausführen“ (das Programm ist nicht signiert).
3. **`Schluessel-setzen.cmd`** doppelklicken und die zwei Schlüssel einfügen (Groq `gsk_…` und OpenRouter `sk-or-…`). Die Eingabe bleibt unsichtbar.
4. Fertig: **rechte Strg-Taste halten**, sprechen, loslassen. Der Text steht am Cursor. Zweimal kurz tippen = freihändig.

Tipps: Einstellungen per Doppelklick aufs Tray-Symbol. Kein Textfeld im Fokus? Der Text liegt in der Zwischenablage (Strg+V). Sagst du „ich möchte einen Prompt machen …“, wird daraus ein ausführlicher, gegliederter Prompt (nur wenn die Glättung auf „KI“ steht).

Datenschutz: Dein Audio geht an Groq (Erkennung), der erkannte Text an OpenRouter (Glättung, Anbieter ohne Datenspeicherung). Verlauf und Einstellungen bleiben auf deinem PC unter `%APPDATA%\TalkMe`.

## Für den Einrichter (Schlüssel verteilen, Kosten im Griff behalten)

- **Schlüssel nie ins Repo, nie in Chats mit KI, nie in E-Mail-Anhänge.** Weitergabe nur persönlich oder über einen Passwort-Manager.
- **Ein Schlüssel pro Person:** in der Groq-Konsole (console.groq.com/keys) und bei OpenRouter (openrouter.ai/settings/keys) je Person einen eigenen Schlüssel anlegen. So lässt sich eine Person sperren, ohne alle zu stören.
- **Kostendeckel bei OpenRouter:** Beim Anlegen eines Schlüssels lässt sich ein Kreditlimit setzen (z. B. 1 $). Damit kann niemand mehr verbrauchen als vorgesehen.
- **Groq-Grenzen gelten pro Organisation**, nicht pro Schlüssel (Gratis-Tarif: 8 Stunden Sprache pro Tag für alle zusammen). Reicht das nicht, in der Groq-Konsole eine Zahlungsmethode hinterlegen: höhere Grenzen, ca. 0,04 $ pro Sprechstunde. Bei erreichter Grenze erkennt TalkMe lokal weiter, nur langsamer.
- **Erwartete Kosten** bei 14 Sprechstunden pro Tag für alle zusammen: Erkennung ca. 0,56 $, KI-Glättung ca. 5–10 Cent. Die Glättungskosten zeigt optional ein eigenes Dashboard (`TALKME_DASHBOARD_*`, siehe README).
- Schlüssel verloren oder weitergegeben? In der jeweiligen Konsole löschen, neuen anlegen, `Schluessel-setzen.cmd` erneut ausführen lassen.
