# Baut das Release-ZIP: self-contained (kein .NET auf dem Ziel-PC nötig) + Installer-Skripte.
# Aufruf: powershell -File scripts\build-release.ps1   -> release\TalkMe-<Version>.zip
$ErrorActionPreference = 'Stop'
$root = Split-Path $PSScriptRoot -Parent
[xml]$proj = Get-Content (Join-Path $root 'src\TalkMe.App\TalkMe.App.csproj')
$version = $proj.Project.PropertyGroup.Version | Where-Object { $_ } | Select-Object -First 1
$stage = Join-Path $root "release\stage"
$out = Join-Path $root "release\TalkMe-$version.zip"

if (Test-Path $stage) { Remove-Item $stage -Recurse -Force }
New-Item -ItemType Directory -Force $stage | Out-Null

dotnet publish (Join-Path $root 'src\TalkMe.App') -c Release -r win-x64 --self-contained true `
    -p:PublishSingleFile=false -p:DebugType=none -o (Join-Path $stage 'TalkMe')
if ($LASTEXITCODE -ne 0) { throw "publish fehlgeschlagen" }

# Pflichtdateien prüfen (die native Spracherkennung muss mit drin sein)
foreach ($f in 'TalkMe.App.exe', 'sherpa-onnx-c-api.dll', 'onnxruntime.dll') {
    if (-not (Test-Path (Join-Path $stage "TalkMe\$f"))) { throw "Fehlt im Paket: $f" }
}

Copy-Item (Join-Path $root 'installer\*') $stage
if (Test-Path $out) { Remove-Item $out }
Compress-Archive -Path (Join-Path $stage '*') -DestinationPath $out
"Fertig: $out ($([math]::Round((Get-Item $out).Length / 1MB, 1)) MB)"
