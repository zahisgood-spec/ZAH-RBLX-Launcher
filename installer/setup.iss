; 展-RBLX多開器 安裝程式 (Inno Setup 6)
; 用法: iscc /DAppVersion=1.3.0 setup.iss   (或直接執行 build-installer.bat)

#ifndef AppVersion
  #define AppVersion "1.3.0"
#endif
#define AppName "展-RBLX多開器"
#define AppExe  "RobloxMultiLauncher.exe"

[Setup]
AppId={{47074638-87EB-453F-BCFC-6DAD198C587E}
AppName={#AppName}
AppVersion={#AppVersion}
AppPublisher=展商城 ZAH-SHOP
AppPublisherURL=https://github.com/zahisgood-spec/ZAH-RBLX-Launcher
; 安裝在目前使用者的資料夾(不需要系統管理員權限,自動更新才能寫入檔案)
PrivilegesRequired=lowest
DefaultDirName={autopf}\ZAH-RBLX-Launcher
DefaultGroupName={#AppName}
DisableProgramGroupPage=yes
SetupIconFile=..\RobloxMultiLauncher\Assets\icon.ico
UninstallDisplayIcon={app}\{#AppExe}
UninstallDisplayName={#AppName}
OutputDir=..\installer-output
OutputBaseFilename=RBLX-Multi-Launcher-Setup-v{#AppVersion}
Compression=lzma2
SolidCompression=yes
WizardStyle=modern
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible
CloseApplications=yes
RestartApplications=no

[Files]
; 內容來自 dotnet publish 的輸出資料夾(exe + Assets\Audio)
Source: "..\publish\*"; DestDir: "{app}"; Flags: recursesubdirs createallsubdirs ignoreversion

[Icons]
; 開始選單
Name: "{autoprograms}\{#AppName}"; Filename: "{app}\{#AppExe}"; WorkingDir: "{app}"
; 桌面(安裝時自動建立,不需勾選)
Name: "{autodesktop}\{#AppName}"; Filename: "{app}\{#AppExe}"; WorkingDir: "{app}"

[Run]
Filename: "{app}\{#AppExe}"; Description: "Launch {#AppName}"; WorkingDir: "{app}"; Flags: nowait postinstall skipifsilent

[UninstallDelete]
; 自動更新可能放進來的額外檔案也一併清掉(帳號資料在 %AppData%,不會被刪)
Type: filesandordirs; Name: "{app}"
