<#
.SYNOPSIS
    Sert les XP publiées en données (Builds/XpData) pour la bibliothèque du Hub, sur le réseau local.
.DESCRIPTION
    Le Hub lit <adresse>/<plateforme>/xps.json puis les catalogues et bundles de chaque XP. Ce script sert le dossier
    tel quel en HTTP (Python, http.server multi-connexions). Il affiche l'adresse à mettre dans la fiche du Hub
    (module Studio, « Adresse des données »). Ctrl+C pour arrêter.
.PARAMETER Root
    Dossier à servir. Défaut : Builds/XpData du projet courant.
.PARAMETER Port
    Port HTTP. Défaut : 8091.
.EXAMPLE
    powershell -ExecutionPolicy Bypass -File Packages/com.evaveo.mrkit/Tools~/Serve-XpData.ps1
#>
param(
    [string]$Root = (Join-Path (Get-Location) 'Builds/XpData'),
    [int]$Port = 8091
)

$ErrorActionPreference = 'Stop'
if (-not (Test-Path $Root)) { Write-Error "Dossier introuvable : $Root (publier une XP d'abord : Gestionnaire d'XP, onglet Build)." }
# py d'abord : "python" peut être le raccourci du Microsoft Store (WindowsApps), qui ne lance rien (2026-12-09).
$python = Get-Command py -ErrorAction SilentlyContinue
if (-not $python) { $python = Get-Command python -All -ErrorAction SilentlyContinue | Where-Object { $_.Source -notlike '*WindowsApps*' } | Select-Object -First 1 }
if (-not $python) { Write-Error 'Python introuvable (https://www.python.org, cocher « Add to PATH »).' }

$ips = Get-NetIPAddress -AddressFamily IPv4 -ErrorAction SilentlyContinue |
    Where-Object { $_.IPAddress -notlike '127.*' -and $_.IPAddress -notlike '169.254.*' -and $_.PrefixOrigin -ne 'WellKnown' } |
    Select-Object -ExpandProperty IPAddress
Write-Host "Serveur des XP : $Root"
foreach ($ip in $ips) { Write-Host "  Adresse pour la fiche du Hub : http://${ip}:$Port" }
foreach ($manifest in Get-ChildItem $Root -Filter xps.json -Recurse) {
    Write-Host "  Manifeste : $($manifest.FullName.Substring($Root.Length).TrimStart('\','/'))"
}
Write-Host "  Pare-feu : si le casque n'y accède pas, autoriser le port $Port en entrant (réseau privé)."
Write-Host 'Ctrl+C pour arrêter.'
# En-têtes CORS : le Hub web (WebGL) est servi depuis une autre adresse que les données.
& $python.Source (Join-Path $PSScriptRoot 'serve_xpdata.py') $Root $Port
