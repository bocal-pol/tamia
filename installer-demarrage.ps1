# Installe Tamia au demarrage de Windows : cree un raccourci dans le dossier Demarrage (shell:startup)
# qui lance lancer-widget.ps1 en silence. A executer une seule fois, depuis le dossier du projet.
# Aucun .exe n'est jamais ecrit sur le disque : le widget est compile en memoire a chaque demarrage.
$ErrorActionPreference = 'Stop'

$ps1 = Join-Path $PSScriptRoot "lancer-widget.ps1"
if (-not (Test-Path $ps1)) {
    Write-Error "lancer-widget.ps1 est introuvable a cote de ce script."
    exit 1
}

$dossierDemarrage = [Environment]::GetFolderPath("Startup")
$raccourci = Join-Path $dossierDemarrage "Tamia.lnk"

$shell = New-Object -ComObject WScript.Shell
$lien = $shell.CreateShortcut($raccourci)
$lien.TargetPath = "powershell.exe"
$lien.Arguments = "-NoProfile -ExecutionPolicy Bypass -WindowStyle Hidden -File `"$ps1`""
$lien.WorkingDirectory = $PSScriptRoot
$lien.Description = "Tamia - widget de bureau"
$lien.Save()

Write-Host "Raccourci cree : $raccourci"
Write-Host "Tamia se lancera automatiquement a la prochaine ouverture de session."
Write-Host "Pour le lancer tout de suite sans redemarrer : powershell -NoProfile -ExecutionPolicy Bypass -WindowStyle Hidden -File `"$ps1`""
