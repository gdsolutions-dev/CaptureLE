# Construit l'installateur signé : publication, signature des binaires, Inno Setup, signature du setup.
# Prérequis : Inno Setup 6, SimplySign Desktop connecté. Résultat : installer\Output\CaptureLE-Setup-<version>.exe
$ErrorActionPreference = "Stop"

# Nouvelle version à chaque installateur : 1.0.4 -> 1.0.5 (reprise par Inno Setup depuis CaptureLE.exe).
$csproj = "$PSScriptRoot\src\CaptureLE\CaptureLE.csproj"
$xml = [IO.File]::ReadAllText($csproj)
$old = [version]([regex]::Match($xml, '<Version>(.+?)</Version>').Groups[1].Value)
$new = "$($old.Major).$($old.Minor).$($old.Build + 1)"
[IO.File]::WriteAllText($csproj, $xml.Replace("<Version>$old</Version>", "<Version>$new</Version>"))
Write-Host "Version $new"

# Runtime .NET embarqué : Windows 11 n'a pas .NET 10, et l'installer demanderait les droits administrateur.
Remove-Item "$PSScriptRoot\publish" -Recurse -ErrorAction SilentlyContinue
dotnet publish "$PSScriptRoot\src\CaptureLE" -c Release -r win-x64 --self-contained true -o "$PSScriptRoot\publish" -nologo -v q
if ($LASTEXITCODE -ne 0) { throw "Échec de la publication (CaptureLE est-il ouvert ?)" }
& "$PSScriptRoot\sign.ps1"

$iscc = @("${env:ProgramFiles(x86)}\Inno Setup 6\ISCC.exe", "$env:ProgramFiles\Inno Setup 6\ISCC.exe",
          "$env:LOCALAPPDATA\Programs\Inno Setup 6\ISCC.exe") | Where-Object { Test-Path $_ } | Select-Object -First 1
if (-not $iscc) { throw "Inno Setup 6 introuvable (winget install JRSoftware.InnoSetup)." }
Remove-Item "$PSScriptRoot\installer\Output" -Recurse -ErrorAction SilentlyContinue
& $iscc /Q "$PSScriptRoot\installer\CaptureLE.iss"
if ($LASTEXITCODE -ne 0) { throw "Échec d'Inno Setup" }

$setup = Get-ChildItem "$PSScriptRoot\installer\Output\CaptureLE-Setup-*.exe"
& "$PSScriptRoot\sign.ps1" -Paths $setup.FullName
