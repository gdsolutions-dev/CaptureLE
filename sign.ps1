# Signe les binaires publiés avec le certificat de signature de code SARL IN SET (Certum, clé sur SimplySign).
# Prérequis : SimplySign Desktop connecté (sinon la clé privée est inaccessible).
# Usage : dotnet publish ... -o publish ; puis .\sign.ps1
param([string]$Dir = "$PSScriptRoot\publish", [string[]]$Paths)

$thumbprint = "0317A239220A65E00165A8973A07837692FB166B"   # CN=SARL IN SET, valide jusqu'au 19/12/2027
$timestamp  = "http://time.certum.pl"                     # horodatage : la signature reste valide après expiration du certificat

$signtool = Get-ChildItem "$env:USERPROFILE\.nuget\packages\microsoft.windows.sdk.buildtools" -Recurse -Filter signtool.exe -ErrorAction SilentlyContinue |
    Where-Object { $_.FullName -match '\\x64\\' } | Sort-Object FullName | Select-Object -Last 1 -ExpandProperty FullName
if (-not $signtool) { $signtool = (Get-Command signtool -ErrorAction SilentlyContinue).Source }
if (-not $signtool) { throw "signtool.exe introuvable (Windows SDK ou paquet NuGet Microsoft.Windows.SDK.BuildTools)." }

$files = if ($Paths) { $Paths } else { "CaptureLE.exe", "CaptureLE.dll", "CaptureLE.Core.dll" | ForEach-Object { Join-Path $Dir $_ } }
& $signtool sign /sha1 $thumbprint /fd sha256 /tr $timestamp /td sha256 /d "CaptureLE" $files
if ($LASTEXITCODE -ne 0) { throw "Échec de la signature (SimplySign est-il connecté ?)" }
& $signtool verify /pa /q $files
if ($LASTEXITCODE -ne 0) { throw "Signature invalide" }
"Signé : $($files -join ', ')"
