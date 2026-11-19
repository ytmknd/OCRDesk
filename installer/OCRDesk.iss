; OCRDesk のインストーラー（Inno Setup 7）。
;
; 直接コンパイルせず、scripts\build-installer.ps1 から作る。スクリプトが .NET ランタイム同梱
; （self-contained）の発行物を artifacts\publish\installer に作り、ランタイムのライセンス文書を
; 添えてから、PublishDir / OutputDir を渡してこのファイルをコンパイルする。
;
; 設計:
; - 現在のユーザーにだけ入れる（管理者権限なし）。設定は %APPDATA%\OCRDesk に置くユーザー単位の作り。
; - ランタイムは同梱するので、配布先に .NET を入れてもらう必要はない。
; - PP-OCRv6 Small（Python + RapidOCR）は同梱しない。任意のタスクで導入スクリプトを実行する。

#ifndef PublishDir
  #define PublishDir AddBackslash(SourcePath) + "..\artifacts\publish\installer"
#endif
#ifndef OutputDir
  #define OutputDir AddBackslash(SourcePath) + "..\artifacts\installer"
#endif

#define AppName "OCRDesk"
#define AppExe "OCRDesk.exe"

#if !FileExists(PublishDir + "\" + AppExe)
  #error 発行物がありません。scripts\build-installer.ps1 から実行してください。
#endif
#if !FileExists(PublishDir + "\licenses\dotnet-LICENSE.txt")
  #error .NET ランタイムのライセンス文書がありません。scripts\build-installer.ps1 から実行してください。
#endif

; バージョンは発行した EXE から読む（csproj の <Version> が唯一の出どころ）。
#define VerMajor
#define VerMinor
#define VerRev
#define VerBuild
#expr GetVersionComponents(PublishDir + "\" + AppExe, VerMajor, VerMinor, VerRev, VerBuild)
#define AppVersion Str(VerMajor) + "." + Str(VerMinor) + "." + Str(VerRev)

[Setup]
; アップグレードとアンインストールはこの ID で同じアプリと判定される。変えないこと。
AppId={{2E1DBCE0-AAAA-4830-8B14-1FE431FB9A1C}
AppName={#AppName}
AppVersion={#AppVersion}
AppVerName={#AppName} {#AppVersion}
AppPublisher=ytmknd
VersionInfoVersion={#AppVersion}
VersionInfoProductName={#AppName}
VersionInfoCompany=ytmknd
DefaultDirName={autopf}\{#AppName}
DisableProgramGroupPage=yes
PrivilegesRequired=lowest
PrivilegesRequiredOverridesAllowed=commandline
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible
; 動作を確認しているのは Windows 11。
MinVersion=10.0.22000
WizardStyle=modern dynamic
SetupIconFile=..\src\OCRDesk\Engine\Resources\ScreenOCR.ico
UninstallDisplayIcon={app}\{#AppExe}
UninstallDisplayName={#AppName}
; 起動中の OCRDesk は Restart Manager で閉じてから上書きする。
CloseApplications=yes
RestartApplications=no
Compression=lzma2/ultra64
SolidCompression=yes
OutputDir={#OutputDir}
OutputBaseFilename=OCRDesk-Setup-{#AppVersion}

; Windows の表示言語が日本語なら日本語、それ以外は英語（アプリ本体と同じ）。言語の選択画面は出さない。
; 表示言語に一致する言語がないときは先頭の言語になるので、英語を先に書く。
ShowLanguageDialog=no
LanguageDetectionMethod=uilanguage

[Languages]
Name: "en"; MessagesFile: "compiler:Default.isl"
Name: "ja"; MessagesFile: "compiler:Languages\Japanese.isl"

[CustomMessages]
en.GroupShell=Explorer:
en.TaskSendTo=Add OCRDesk to the "Send to" menu (OCR several PNG, JPEG, and PDF files at once)
en.GroupEngine=OCR engine:
en.TaskPpOcr=Install PP-OCRv6 Small (requires Python 3 and an internet connection)
en.StatusPpOcr=Installing PP-OCRv6 Small…
ja.GroupShell=エクスプローラー:
ja.TaskSendTo=右クリックの「送る」に OCRDesk を追加する（PNG・JPEG・PDF をまとめて OCR できます）
ja.GroupEngine=OCR エンジン:
ja.TaskPpOcr=PP-OCRv6 Small を導入する（Python 3 とインターネット接続が必要）
ja.StatusPpOcr=PP-OCRv6 Small を導入しています…

[Tasks]
Name: "desktopicon"; Description: "{cm:CreateDesktopIcon}"; GroupDescription: "{cm:AdditionalIcons}"; Flags: unchecked
Name: "sendto"; Description: "{cm:TaskSendTo}"; GroupDescription: "{cm:GroupShell}"
Name: "ppocr"; Description: "{cm:TaskPpOcr}"; GroupDescription: "{cm:GroupEngine}"; Flags: unchecked

[Files]
Source: "{#PublishDir}\*"; DestDir: "{app}"; Flags: ignoreversion recursesubdirs createallsubdirs
Source: "licenses\*"; DestDir: "{app}\licenses"; Flags: ignoreversion
Source: "..\scripts\install-ppocrv6-small.ps1"; DestDir: "{app}\scripts"; Flags: ignoreversion
Source: "..\README.md"; DestDir: "{app}"; Flags: ignoreversion

[Icons]
Name: "{autoprograms}\{#AppName}"; Filename: "{app}\{#AppExe}"
Name: "{autodesktop}\{#AppName}"; Filename: "{app}\{#AppExe}"; Tasks: desktopicon
; 「送る」で渡されたファイルは引数として届き、GUI がそのまま一覧に読み込む。
Name: "{usersendto}\{#AppName}"; Filename: "{app}\{#AppExe}"; Tasks: sendto

[Run]
; コンソールは隠さない。pip の失敗が見えなくなるため。失敗時はスクリプトが Enter 待ちで止まる。
Filename: "{sys}\WindowsPowerShell\v1.0\powershell.exe"; Parameters: "-NoProfile -ExecutionPolicy Bypass -File ""{app}\scripts\install-ppocrv6-small.ps1"" -PauseOnError"; StatusMsg: "{cm:StatusPpOcr}"; Tasks: ppocr; Flags: waituntilterminated
Filename: "{app}\{#AppExe}"; Description: "{cm:LaunchProgram,{#AppName}}"; Flags: nowait postinstall skipifsilent

; 設定（%APPDATA%\OCRDesk\config.json）はアンインストールしても残す。再インストール時に引き継ぐため。
