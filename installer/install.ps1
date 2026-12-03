# TalkMe installieren (ohne Admin): kopiert das Programm nach %LOCALAPPDATA%\Programs\TalkMe,
# legt eine Startmenü-Verknüpfung an und startet TalkMe. TalkMe trägt sich beim Start selbst in den Autostart ein
# (abschaltbar in den Einstellungen). Daten (Modell, Einstellungen, Verlauf) liegen in %APPDATA%\TalkMe.
$ErrorActionPreference = 'Stop'
$src = Join-Path $PSScriptRoot 'TalkMe'
$dst = Join-Path $env:LOCALAPPDATA 'Programs\TalkMe'

Write-Host "TalkMe wird installiert nach $dst ..."
# Laufende Version beenden, sonst sind die Dateien gesperrt
$running = Get-Process TalkMe.App -ErrorAction SilentlyContinue
if ($running) {
    $running | Stop-Process -Force
    $running | Wait-Process -Timeout 10 -ErrorAction SilentlyContinue
}

New-Item -ItemType Directory -Force $dst | Out-Null
Copy-Item (Join-Path $src '*') $dst -Recurse -Force

$exe = Join-Path $dst 'TalkMe.App.exe'
$startMenu = Join-Path $env:APPDATA 'Microsoft\Windows\Start Menu\Programs\TalkMe.lnk'
$sh = New-Object -ComObject WScript.Shell
$lnk = $sh.CreateShortcut($startMenu)
$lnk.TargetPath = $exe
$lnk.WorkingDirectory = $dst
$lnk.Description = 'TalkMe – Diktieren: Taste halten, sprechen, loslassen'
$lnk.Save()

Start-Process $exe -WorkingDirectory $dst
Write-Host ''
Write-Host 'Fertig. TalkMe läuft jetzt (blauer Punkt unten rechts im Infobereich).'
Write-Host 'Beim ersten Start wird einmalig das Sprachmodell geladen (~105 MB), danach alles offline.'
Write-Host 'Diktieren: rechte Strg-Taste halten, sprechen, loslassen.'
Write-Host 'Einstellungen: Doppelklick oder Rechtsklick auf das TalkMe-Symbol.'
