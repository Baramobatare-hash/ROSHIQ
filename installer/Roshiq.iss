; ROSHIQ — переходный установщик Roshiq-Setup-<версия>.exe (Inno Setup 6/7).
;
; С 0.34 ROSHIQ ставится и обновляется через Velopack (папка %LocalAppData%\Roshiq, обновления — только изменённая часть).
; Этот маленький установщик нужен для перехода: старые версии (до 0.34) скачивают из релиза именно Roshiq-Setup-*.exe,
; сверяют его с SHA256SUMS.txt и запускают с ключами Inno Setup (/VERYSILENT …). Он:
;   1) закрывает старую копию ROSHIQ;
;   2) запускает установщик Velopack (лежит внутри) — тот ставит программу, создаёт ярлыки и запускает её;
;   3) убирает старую установку: папку программы, ярлыки в меню «Пуск» и запись в «Установке и удалении программ».
; Настройки и история (%AppData%\Roshiq) не трогаются. Для новой установки он тоже подходит — просто без шага 3.
;
; build.ps1 передаёт /DAppVersion=… и /DVeloSetup=<путь к Setup.exe от vpk pack>.
#define AppName "ROSHIQ"
#ifndef AppVersion
  #define AppVersion "0.0.0"
#endif
#ifndef VeloSetup
  #define VeloSetup "..\dist\velopack\Roshiq-win-Setup.exe"
#endif

[Setup]
; тот же AppId, что у прежнего установщика: Inno Setup узнаёт старую установку и её папку
AppId={{7B1C2E64-5F0A-4C61-9D3E-0D0A7A5E2B11}
AppName={#AppName}
AppVersion={#AppVersion}
AppPublisher=ROSHIQ (неофициальный проект, не связан с Valve)
; своей папки нет: программу ставит Velopack, а старую папку находим по записи прежнего установщика в реестре
CreateAppDir=no
; сам переходный установщик ничего не регистрирует: удалять программу будет Velopack
Uninstallable=no
PrivilegesRequired=lowest
OutputDir=..\dist
OutputBaseFilename=Roshiq-Setup-{#AppVersion}
SetupIconFile=..\src\Roshiq.App\Assets\roshiq.ico
VersionInfoVersion={#AppVersion}
VersionInfoProductName={#AppName}
VersionInfoDescription={#AppName} Setup
; Подпись: build.ps1 передаёт /DSign и команду /Sroshiq=…, если настроен сертификат (см. RELEASING.md)
#ifdef Sign
SignTool=roshiq
#endif
Compression=lzma2
SolidCompression=yes
WizardStyle=modern
; без лишних страниц: одно окно с ходом установки
DisableWelcomePage=yes
DisableDirPage=yes
DisableProgramGroupPage=yes
DisableReadyPage=yes
DisableFinishedPage=yes
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible
MinVersion=10.0.17763
CloseApplications=no
RestartApplications=no

[Languages]
Name: "russian"; MessagesFile: "compiler:Languages\Russian.isl"
Name: "english"; MessagesFile: "compiler:Default.isl"

[CustomMessages]
russian.Moving=Устанавливаю ROSHIQ…
english.Moving=Installing ROSHIQ…
russian.VeloFailed=Не удалось установить ROSHIQ (код %1). Скачайте установщик заново со страницы релизов: https://github.com/Baramobatare-hash/ROSHIQ/releases
english.VeloFailed=Could not install ROSHIQ (code %1). Please download the installer again from https://github.com/Baramobatare-hash/ROSHIQ/releases

[Files]
Source: "{#VeloSetup}"; DestDir: "{tmp}"; DestName: "RoshiqVelopackSetup.exe"; Flags: ignoreversion deleteafterinstall

[Code]
const
  InnoKey = 'Software\Microsoft\Windows\CurrentVersion\Uninstall\{7B1C2E64-5F0A-4C61-9D3E-0D0A7A5E2B11}_is1';

function OldInstallDir(): String;
begin
  Result := '';
  if not RegQueryStringValue(HKCU, InnoKey, 'InstallLocation', Result) then
    RegQueryStringValue(HKCU, InnoKey, 'Inno Setup: App Path', Result);
  Result := RemoveBackslashUnlessRoot(Result);
end;

function IsRunning(): Boolean;
var
  Code: Integer;
begin
  // tasklist | find вернёт 0, если процесс найден
  Result := Exec(ExpandConstant('{cmd}'), '/C tasklist /FI "IMAGENAME eq Roshiq.exe" /NH | find /I "Roshiq.exe" >nul',
    '', SW_HIDE, ewWaitUntilTerminated, Code) and (Code = 0);
end;

procedure CloseOldCopy();
var
  Code, I: Integer;
begin
  if not IsRunning() then exit;
  Log('ROSHIQ запущен — закрываю старую копию');
  // сначала вежливо, потом принудительно (настройки ROSHIQ сохраняет сразу при изменении)
  Exec(ExpandConstant('{sys}\taskkill.exe'), '/IM Roshiq.exe', '', SW_HIDE, ewWaitUntilTerminated, Code);
  for I := 1 to 10 do
  begin
    if not IsRunning() then exit;
    Sleep(500);
  end;
  Exec(ExpandConstant('{sys}\taskkill.exe'), '/F /IM Roshiq.exe', '', SW_HIDE, ewWaitUntilTerminated, Code);
  Sleep(1000);
end;

procedure RemoveOldInstall();
var
  Dir: String;
begin
  Dir := OldInstallDir();
  // только папка старой установки Inno Setup (в ней лежит деинсталлятор) и не папка Velopack
  if (Dir <> '') and FileExists(AddBackslash(Dir) + 'unins000.exe')
     and (CompareText(Dir, ExpandConstant('{localappdata}\Roshiq')) <> 0) then
  begin
    Log('Удаляю старую папку программы: ' + Dir);
    DelTree(Dir, True, True, True);
  end;
  // старая папка ярлыков «Пуск → ROSHIQ» (Velopack кладёт свой ярлык прямо в «Программы»)
  DelTree(ExpandConstant('{userprograms}\ROSHIQ'), True, True, True);
  // ярлык старой версии на рабочем столе Velopack уже перезаписал своим (то же имя ROSHIQ.lnk)
  RegDeleteKeyIncludingSubkeys(HKCU, InnoKey);
end;

procedure CurStepChanged(CurStep: TSetupStep);
var
  Code: Integer;
begin
  if CurStep <> ssPostInstall then exit;
  WizardForm.StatusLabel.Caption := CustomMessage('Moving');
  CloseOldCopy();
  // Velopack ставит программу в %LocalAppData%\Roshiq, создаёт ярлыки и сам запускает ROSHIQ
  if not Exec(ExpandConstant('{tmp}\RoshiqVelopackSetup.exe'), '--silent', '', SW_SHOWNORMAL, ewWaitUntilTerminated, Code) or (Code <> 0) then
  begin
    Log('Установщик Velopack завершился с кодом ' + IntToStr(Code) + ' — старая установка не тронута');
    SuppressibleMsgBox(FmtMessage(CustomMessage('VeloFailed'), [IntToStr(Code)]), mbError, MB_OK, IDOK);
    exit;
  end;
  RemoveOldInstall();
  // если Velopack по какой-то причине не запустил программу — запускаем сами
  Sleep(3000);
  if not IsRunning() and FileExists(ExpandConstant('{localappdata}\Roshiq\current\Roshiq.exe')) then
    Exec(ExpandConstant('{localappdata}\Roshiq\current\Roshiq.exe'), '', '', SW_SHOWNORMAL, ewNoWait, Code);
end;
