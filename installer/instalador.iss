; Instalador do GameModeHub (Inno Setup 6).
; Uso (o ISCC fica em %LOCALAPPDATA%\gmhb\inno):
;   ISCC /DEdicao=Padrao /DVersao=3.4.14 /DOrigem=<pasta com os .exe> /DIcone=<caminho do icone.ico> /O<pasta de saida> instalador.iss
;   ISCC /DEdicao=Lite   ...mesmos parametros...
;
; Instala só para o usuário atual (sem pedir administrador) em %LOCALAPPDATA%\Programs\GameModeHub.
; Isso é de propósito: o botão "Baixar e instalar agora" do app precisa poder trocar o .exe sem pedir permissão.
; Os dados do usuário (modos, configurações) ficam em %APPDATA%\GameModeHub e NÃO são apagados ao desinstalar,
; a não ser que a pessoa responda "Sim" na pergunta do desinstalador.

#ifndef Edicao
  #define Edicao "Padrao"
#endif
#ifndef Versao
  #define Versao "0.0.0"
#endif
#ifndef Origem
  #define Origem "."
#endif
#ifndef Icone
  #define Icone "icone.ico"
#endif

#if Edicao == "Lite"
  ; 3.4.28: o nome mostrado é "GameModeOn"; .exe, pasta e AppId continuam os mesmos para instalar por cima
  #define NomeApp "GameModeOn"
  #define ExeApp "GameModeHub-Lite.exe"
  #define IdApp "{{6F1D3A52-8B7C-4E0A-9C21-5D7E4B8A1F30}"
  #define PastaApp "GameModeHub Lite"
  #define SaidaArq "GameModeHub-Lite-Setup"
#else
  #define NomeApp "GameModeHub"
  #define ExeApp "GameModeHub.exe"
  #define IdApp "{{2B8E5C74-1A93-4D6F-8E05-C3A9F7D24B61}"
  #define PastaApp "GameModeHub"
  #define SaidaArq "GameModeHub-Setup"
#endif

[Setup]
AppId={#IdApp}
AppName={#NomeApp}
AppVersion={#Versao}
AppVerName={#NomeApp} {#Versao}
AppPublisher=e_Almeida25
AppPublisherURL=https://github.com/enzoleite78-svg/GameModeHub-Desktop
AppSupportURL=https://github.com/enzoleite78-svg/GameModeHub-Desktop/issues
AppUpdatesURL=https://github.com/enzoleite78-svg/GameModeHub-Desktop/releases
VersionInfoVersion={#Versao}.0
VersionInfoProductName={#NomeApp}
VersionInfoDescription=Instalador do {#NomeApp}
DefaultDirName={autopf}\{#PastaApp}
DefaultGroupName={#NomeApp}
DisableProgramGroupPage=yes
PrivilegesRequired=lowest
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible
OutputBaseFilename={#SaidaArq}
SetupIconFile={#Icone}
UninstallDisplayIcon={app}\{#ExeApp}
UninstallDisplayName={#NomeApp}
Compression=lzma2/max
SolidCompression=yes
WizardStyle=modern
; fecha o app (se estiver aberto ou na bandeja) antes de trocar os arquivos
#ifndef SemMutex
AppMutex=GameModeHub.Unica
#endif
CloseApplications=yes
RestartApplications=no
DisableWelcomePage=no

[Languages]
Name: "brazilianportuguese"; MessagesFile: "compiler:Languages\BrazilianPortuguese.isl"

[Tasks]
Name: "desktopicon"; Description: "Criar um atalho na área de trabalho"; GroupDescription: "Atalhos:"; Flags: unchecked
Name: "startup"; Description: "Abrir o {#NomeApp} junto com o Windows (minimizado na bandeja)"; GroupDescription: "Opções:"; Flags: unchecked

[Files]
Source: "{#Origem}\{#ExeApp}"; DestDir: "{app}"; Flags: ignoreversion
Source: "{#Origem}\LEIAME.txt"; DestDir: "{app}"; Flags: ignoreversion isreadme

#if Edicao == "Lite"
[InstallDelete]
; atalhos com os nomes antigos ("GameModeHub Lite" até a 3.4.27, "GameModeOn Lite" na 3.4.28)
Type: files; Name: "{autoprograms}\GameModeHub Lite.lnk"
Type: files; Name: "{autodesktop}\GameModeHub Lite.lnk"
Type: files; Name: "{autoprograms}\GameModeOn Lite.lnk"
Type: files; Name: "{autodesktop}\GameModeOn Lite.lnk"
#endif

[Icons]
Name: "{autoprograms}\{#NomeApp}"; Filename: "{app}\{#ExeApp}"
Name: "{autodesktop}\{#NomeApp}"; Filename: "{app}\{#ExeApp}"; Tasks: desktopicon

[Registry]
; o mesmo valor que o próprio app grava em Geral → "Iniciar com o Windows"
Root: HKCU; Subkey: "Software\Microsoft\Windows\CurrentVersion\Run"; ValueType: string; ValueName: "GameModeHub"; ValueData: """{app}\{#ExeApp}"" --minimizado"; Tasks: startup; Flags: uninsdeletevalue

[Run]
Filename: "{app}\{#ExeApp}"; Description: "Abrir o {#NomeApp} agora"; Flags: nowait postinstall skipifsilent

[Code]
#if Edicao == "Lite"
// A Lite é pequena porque usa o .NET 10 Desktop do Windows. Se faltar, avisa e abre o download oficial da Microsoft.
function TemDotNet10: Boolean;
var
  Achado: TFindRec;
begin
  Result := False;
  if FindFirst(ExpandConstant('{commonpf64}\dotnet\shared\Microsoft.WindowsDesktop.App\10.*'), Achado) then
  begin
    Result := True;
    FindClose(Achado);
  end;
end;

procedure CurPageChanged(CurPageID: Integer);
var
  Erro: Integer;
begin
  if (CurPageID = wpFinished) and (not TemDotNet10) then
    if SuppressibleMsgBox('A edição Lite precisa do ".NET 10 Desktop Runtime" (gratuito, da Microsoft), que não está neste PC.'#13#10#13#10 +
       'Abrir a página oficial de download agora? Escolha "Desktop Runtime" para x64.',
       mbConfirmation, MB_YESNO, IDNO) = IDYES then
      ShellExec('open', 'https://dotnet.microsoft.com/download/dotnet/10.0', '', '', SW_SHOWNORMAL, ewNoWait, Erro);
end;
#endif
// Ao desinstalar, pergunta se também apaga os modos e configurações (padrão: NÃO apagar).
procedure CurUninstallStepChanged(CurUninstallStep: TUninstallStep);
var
  Dados: String;
begin
  if CurUninstallStep = usPostUninstall then
  begin
    Dados := ExpandConstant('{userappdata}\GameModeHub');
    if DirExists(Dados) then
      if SuppressibleMsgBox('Apagar também os seus modos e configurações do GameModeHub?'#13#10#13#10 +
         'Escolha "Não" se pretende instalar de novo depois: tudo volta como estava.',
         mbConfirmation, MB_YESNO or MB_DEFBUTTON2, IDNO) = IDYES then
        DelTree(Dados, True, True, True);
  end;
end;
