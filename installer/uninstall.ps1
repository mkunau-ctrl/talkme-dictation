# TalkMe entfernen: Programm, Startmenü-Verknüpfung und Autostart. Die Daten in %APPDATA%\TalkMe
# (Sprachmodell, Einstellungen, Verlauf) bleiben, außer man bestätigt das Löschen.
$dst = Join-Path $env:LOCALAPPDATA 'Programs\TalkMe'
$running = Get-Process TalkMe.App -ErrorAction SilentlyContinue
if ($running) {
    $running | Stop-Process -Force
    $running | Wait-Process -Timeout 10 -ErrorAction SilentlyContinue
}
Remove-ItemProperty 'HKCU:\Software\Microsoft\Windows\CurrentVersion\Run' -Name 'TalkMe' -ErrorAction SilentlyContinue
Remove-Item (Join-Path $env:APPDATA 'Microsoft\Windows\Start Menu\Programs\TalkMe.lnk') -ErrorAction SilentlyContinue
if (Test-Path $dst) { Remove-Item $dst -Recurse -Force }
Write-Host 'TalkMe wurde entfernt.'
$data = Join-Path $env:APPDATA 'TalkMe'
if (Test-Path $data) {
    $a = Read-Host "Auch Sprachmodell, Einstellungen und Verlauf löschen ($data)? [j/N]"
    if ($a -match '^[jJyY]') { Remove-Item $data -Recurse -Force; Write-Host 'Daten gelöscht.' }
    else { Write-Host 'Daten bleiben erhalten.' }
}
