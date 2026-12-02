<#
.SYNOPSIS
  Contrôle de secrets du dépôt Git du paquet MR Kit, avant tout push.
.DESCRIPTION
  Cherche dans les fichiers suivis (git ls-files) ET dans tout l'historique (git log -p --all) : jetons, clés Google,
  adresses du réseau local, chemins du poste. Les valeurs à chercher en plus sont lues dans -SecretsFile (chaque chaîne
  entre accents graves d'au moins 16 caractères) : ce script n'en contient aucune.
  Une ligne par trouvaille « <fichier ou commit>:<ligne>: <motif> », sans jamais afficher la valeur trouvée.
  Code de sortie : 0 = propre, 1 = trouvé, 2 = erreur.
#>
param(
    [Parameter(Mandatory = $true)][string]$RepoPath,
    [string]$SecretsFile
)

$ErrorActionPreference = 'Stop'
if (-not (Test-Path (Join-Path $RepoPath '.git'))) { Write-Output "ERREUR $RepoPath n'est pas un dépôt Git"; exit 2 }

$patterns = [ordered]@{
    'client_secret'           = 'client_secret'
    'private_key'             = '"private_key"'
    'service_account'         = 'service_account'
    'clé Google (AIza)'       = 'AIza[0-9A-Za-z_\-]{35}'
    'client OAuth Google'     = '\.apps\.googleusercontent\.com'
    'jeton Bearer'            = 'Bearer [A-Za-z0-9]{16,}'
    'adresse IP privée'       = '\b(192\.168|10\.\d+|172\.(1[6-9]|2\d|3[01]))\.\d+\.\d+'
    'port du serveur de build' = '\b8420\b'
    'chemin du poste (D:\_Seb)' = 'D:\\_Seb'
    'chemin du poste (ProjetsTests)' = 'ProjetsTests'
}
if ($SecretsFile) {
    if (-not (Test-Path $SecretsFile)) { Write-Output "ERREUR fichier de secrets introuvable"; exit 2 }
    $i = 0
    foreach ($m in [regex]::Matches((Get-Content $SecretsFile -Raw), '`([^`]{16,})`')) {
        $i++
        $patterns["secret n°$i du fichier de secrets"] = [regex]::Escape($m.Groups[1].Value)
    }
}

$found = 0
Push-Location $RepoPath
try {
    foreach ($file in (git ls-files)) {
        if ((Split-Path $file -Leaf) -ieq 'CLAUDE.local.md') { Write-Output "${file}:0: fichier CLAUDE.local.md suivi"; $found++ }
        if ($file -like 'Tools~/Check-Secrets.ps1' -or $file -like '*/ArchitectureTests.cs') { continue }   # contient les motifs, pas de valeur
        $n = 0
        foreach ($line in (Get-Content -LiteralPath $file -ErrorAction SilentlyContinue)) {
            $n++
            foreach ($k in $patterns.Keys) {
                if ($line -match $patterns[$k]) { Write-Output "${file}:${n}: $k"; $found++ }
            }
        }
    }
    $commit = ''; $path = ''
    foreach ($line in (git log -p --all --no-color)) {
        if ($line -match '^commit ([0-9a-f]{7})') { $commit = $Matches[1]; continue }
        if ($line -match '^\+\+\+ b/(.*)$') { $path = $Matches[1]; continue }
        if (-not $line.StartsWith('+') -and -not $line.StartsWith('-')) { continue }
        if ($path -like 'Tools~/Check-Secrets.ps1' -or $path -like '*/ArchitectureTests.cs') { continue }
        foreach ($k in $patterns.Keys) {
            if ($line -match $patterns[$k]) { Write-Output "commit ${commit}:${path}: $k"; $found++ }
        }
    }
}
finally { Pop-Location }

if ($found -gt 0) { Write-Output "ERREUR $found trouvaille(s)"; exit 1 }
Write-Output 'OK aucun secret'
exit 0
