# Compila o VesperianAgent.exe com o compilador C# que já vem no Windows (.NET Framework 4).
param([string]$Saida = (Join-Path $PSScriptRoot "VesperianAgent.exe"))
$ErrorActionPreference = "Stop"
$csc = Join-Path $env:WINDIR "Microsoft.NET\Framework64\v4.0.30319\csc.exe"
if (-not (Test-Path $csc)) { $csc = Join-Path $env:WINDIR "Microsoft.NET\Framework\v4.0.30319\csc.exe" }
$icone = Join-Path (Split-Path -Parent $PSScriptRoot) "instalador\icone.ico"
$fontes = Get-ChildItem (Join-Path $PSScriptRoot "src") -Filter *.cs | ForEach-Object { $_.FullName }
& $csc /nologo /target:winexe /optimize+ /codepage:65001 "/win32icon:$icone" `
    /reference:System.dll /reference:System.Core.dll /reference:System.Drawing.dll `
    /reference:System.Windows.Forms.dll /reference:System.Security.dll /reference:Accessibility.dll `
    "/out:$Saida" $fontes
if ($LASTEXITCODE -ne 0) { throw "O agente não compilou." }
Write-Host "Agente: $Saida"
