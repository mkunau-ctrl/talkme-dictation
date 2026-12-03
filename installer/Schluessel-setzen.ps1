# Traegt die zwei Schluessel (Groq + OpenRouter) als Benutzer-Umgebungsvariablen ein und startet TalkMe neu.
# Die Eingabe bleibt unsichtbar, nichts wird in Dateien geschrieben. Schluessel bekommst du vom Einrichter, nie aus dem Internet.
$ErrorActionPreference = 'Stop'
function Lies([string]$frage) {
    $s = Read-Host $frage -AsSecureString
    $b = [Runtime.InteropServices.Marshal]::SecureStringToBSTR($s)
    try { return [Runtime.InteropServices.Marshal]::PtrToStringBSTR($b).Trim() } finally { [Runtime.InteropServices.Marshal]::ZeroFreeBSTR($b) }
}
$groq = Lies 'Groq-Schluessel (beginnt mit gsk_)'
$router = Lies 'OpenRouter-Schluessel (beginnt mit sk-or-)'
if ($groq -notmatch '^gsk_') { throw 'Das sieht nicht wie ein Groq-Schluessel aus (gsk_...).' }
if ($router -notmatch '^sk-or-') { throw 'Das sieht nicht wie ein OpenRouter-Schluessel aus (sk-or-...).' }
[Environment]::SetEnvironmentVariable('TALKME_GROQ_KEY', $groq, 'User')
[Environment]::SetEnvironmentVariable('TALKME_OPENROUTER_KEY', $router, 'User')
$running = Get-Process TalkMe.App -ErrorAction SilentlyContinue
if ($running) { $running | Stop-Process -Force; $running | Wait-Process -Timeout 10 -ErrorAction SilentlyContinue }
$exe = Join-Path $env:LOCALAPPDATA 'Programs\TalkMe\TalkMe.App.exe'
if (Test-Path $exe) { Start-Process $exe -WorkingDirectory (Split-Path $exe) }
Write-Host 'Fertig. TalkMe laeuft mit deinen Schluesseln: rechte Strg halten, sprechen, loslassen.'
