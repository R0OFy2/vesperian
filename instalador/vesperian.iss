; Instalador do Vesperian (Inno Setup 6). Gerado por instalador\gerar.ps1.
#define Versao GetEnv("VESPERIAN_VERSAO")
#if Versao == ""
  #define Versao "0.1.0"
#endif

[Setup]
AppId={{6B0C1D2E-7F4A-4E5B-9C3D-2A1B0E9F8D7C}
AppName=Vesperian
AppVersion={#Versao}
AppPublisher=Vesperian
AppPublisherURL=https://github.com/R0OFy2/vesperian
DefaultDirName={localappdata}\Programs\Vesperian
DefaultGroupName=Vesperian
DisableProgramGroupPage=yes
PrivilegesRequired=lowest
OutputDir=..\saida
OutputBaseFilename=Vesperian-Setup-{#Versao}
SetupIconFile=icone.ico
UninstallDisplayIcon={app}\vesperian.exe
Compression=lzma2
SolidCompression=yes
WizardStyle=modern
LicenseFile=..\LICENSE

[Languages]
Name: "pt"; MessagesFile: "compiler:Languages\BrazilianPortuguese.isl"

[Tasks]
Name: "atalho"; Description: "Criar atalho na Área de Trabalho"
Name: "iniciar"; Description: "Ligar o Vesperian junto com o Windows"
Name: "virtualbox"; Description: "Instalar o VirtualBox (para criar as VMs)"; Check: not TemVirtualBox

[Files]
Source: "..\saida\servidor\*"; DestDir: "{app}"; Flags: recursesubdirs ignoreversion
Source: "..\saida\agente\VesperianAgent.exe"; DestDir: "{app}\agente"; Flags: ignoreversion

[Icons]
Name: "{group}\Vesperian"; Filename: "{app}\vesperian.exe"
Name: "{group}\Desinstalar o Vesperian"; Filename: "{uninstallexe}"
Name: "{userdesktop}\Vesperian"; Filename: "{app}\vesperian.exe"; Tasks: atalho
Name: "{userstartup}\Vesperian"; Filename: "{app}\vesperian.exe"; Parameters: "--sem-navegador"; Tasks: iniciar

[Run]
Filename: "winget.exe"; Parameters: "install --id Oracle.VirtualBox -e --accept-package-agreements --accept-source-agreements"; StatusMsg: "Instalando o VirtualBox..."; Flags: runhidden waituntilterminated; Tasks: virtualbox
Filename: "{app}\vesperian.exe"; Description: "Abrir o Vesperian agora"; Flags: nowait postinstall skipifsilent

[UninstallRun]
Filename: "taskkill.exe"; Parameters: "/IM vesperian.exe /F"; Flags: runhidden; RunOnceId: "fechar"

[Code]
function TemVirtualBox: Boolean;
begin
  Result := FileExists(ExpandConstant('{commonpf64}\Oracle\VirtualBox\VBoxManage.exe'));
end;
