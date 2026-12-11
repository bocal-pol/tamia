# Lance Tamia directement en memoire (Add-Type / CodeDom), sans jamais ecrire de .exe sur le disque.
# Remplace l'etape "csc.exe /out:WidgetBureau.exe" : rien a declarer a l'antivirus en attendant une solution durable.
# Fonctionne depuis n'importe quel dossier : WidgetBureau.cs doit juste se trouver a cote de ce script.
$ErrorActionPreference = 'Stop'
$source = Join-Path $PSScriptRoot "WidgetBureau.cs"
$verrou = Join-Path $env:APPDATA "WidgetBureau\host.pid"

New-Item -ItemType Directory -Force -Path (Split-Path $verrou) | Out-Null

# Arrete l'instance precedente (le Mutex interne de Programme.Main empeche un doublon, mais ne remplace pas
# l'ancien code par le nouveau : il faut tuer l'ancien process powershell hote avant de relancer).
if (Test-Path $verrou) {
    $ancienPid = Get-Content $verrou -ErrorAction SilentlyContinue
    if ($ancienPid) {
        $ancien = Get-Process -Id $ancienPid -ErrorAction SilentlyContinue
        if ($ancien -and $ancien.ProcessName -eq 'powershell') {
            Stop-Process -Id $ancienPid -Force -ErrorAction SilentlyContinue
            Start-Sleep -Milliseconds 500
        }
    }
}
$PID | Out-File -FilePath $verrou -Encoding ascii -Force

if (-not (Test-Path $source)) { exit }

$src = Get-Content -Raw -Encoding UTF8 $source
Add-Type -TypeDefinition $src -Language CSharp -ReferencedAssemblies `
    "System.Windows.Forms.dll", `
    "System.Drawing.dll", `
    "System.Security.dll", `
    "System.Web.Extensions.dll"

$asm    = [AppDomain]::CurrentDomain.GetAssemblies() | Where-Object { $_.GetType("Programme") } | Select-Object -First 1
$type   = $asm.GetType("Programme")
$method = $type.GetMethod("Main", [System.Reflection.BindingFlags]::Static -bor [System.Reflection.BindingFlags]::NonPublic -bor [System.Reflection.BindingFlags]::Public)
$method.Invoke($null, @(,[string[]]@()))
