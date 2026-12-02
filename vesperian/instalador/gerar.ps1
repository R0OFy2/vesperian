# Gera o instalador Vesperian-Setup.exe no Windows.
# Precisa de: Python 3.11+, Inno Setup 6 (iscc.exe) e o .NET Framework 4 (já vem no Windows).
param([string]$Versao = "0.1.0")
$ErrorActionPreference = "Stop"
$raiz = Split-Path -Parent $PSScriptRoot
$saida = Join-Path $raiz "saida"
Remove-Item -Recurse -Force $saida -ErrorAction SilentlyContinue
New-Item -ItemType Directory -Force "$saida\agente" | Out-Null

Write-Host "1/3 Compilando o agente do Windows"
& (Join-Path $raiz "agente-windows\compilar.ps1") -Saida "$saida\agente\VesperianAgent.exe"

Write-Host "2/3 Empacotando o servidor"
python -m pip install --quiet pyinstaller "$raiz\servidor"
python -m PyInstaller --noconfirm --clean --windowed --name vesperian `
    --icon "$PSScriptRoot\icone.ico" `
    --distpath "$saida" --workpath "$saida\build" --specpath "$saida\build" `
    --collect-data vesperian --paths "$raiz\servidor" `
    "$PSScriptRoot\iniciar.py"
Rename-Item "$saida\vesperian" "servidor"

Write-Host "3/3 Gerando o instalador"
$iscc = @("${env:ProgramFiles(x86)}\Inno Setup 6\ISCC.exe", "$env:ProgramFiles\Inno Setup 6\ISCC.exe") |
    Where-Object { Test-Path $_ } | Select-Object -First 1
if (-not $iscc) { throw "Inno Setup 6 não encontrado (https://jrsoftware.org/isdl.php)." }
$env:VESPERIAN_VERSAO = $Versao
& $iscc "$PSScriptRoot\vesperian.iss"
Write-Host "Pronto: $saida\Vesperian-Setup-$Versao.exe"
