; Setup für WinzerAI (Inno Setup 6). Gebaut von installer\build.ps1 und der Release-Pipeline:
;   ISCC /DAppVersion=0.1.0 /DArch=x64 /DSourceDir=..\artifacts\publish\win-x64 installer\WinzerAI.iss
; Installiert für den angemeldeten Benutzer ohne Administratorrechte. Spielstände liegen unter
; %LOCALAPPDATA%\WinzerAI\Spielstände und bleiben bei Update und Deinstallation erhalten.

#ifndef AppVersion
  #define AppVersion "0.0.0"
#endif
#ifndef Arch
  #define Arch "x64"
#endif
#ifndef SourceDir
  #define SourceDir "..\artifacts\publish\win-" + Arch
#endif
#ifndef OutputDir
  #define OutputDir "..\artifacts"
#endif

[Setup]
AppId={{6F0B7C0E-6C5B-4E0C-9F4B-57A3D1C2A9E1}
AppName=WinzerAI
AppVersion={#AppVersion}
AppPublisher=teebeast
DefaultDirName={localappdata}\Programs\WinzerAI
DefaultGroupName=WinzerAI
DisableProgramGroupPage=yes
DisableDirPage=auto
PrivilegesRequired=lowest
OutputDir={#OutputDir}
OutputBaseFilename=WinzerAI-{#AppVersion}-{#Arch}-setup
Compression=lzma2/max
SolidCompression=yes
WizardStyle=modern
ShowLanguageDialog=auto
LicenseFile=..\LICENSE
UninstallDisplayIcon={app}\WinzerAI.exe
UninstallDisplayName=WinzerAI
CloseApplications=yes
#if Arch == "arm64"
ArchitecturesAllowed=arm64
ArchitecturesInstallIn64BitMode=arm64
#else
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible
#endif

[Languages]
; Die Sprache richtet sich nach Windows; weder Deutsch noch Englisch: Der Assistent fragt nach
Name: "english"; MessagesFile: "compiler:Default.isl"
Name: "german"; MessagesFile: "compiler:Languages\German.isl"

[Tasks]
Name: "desktopicon"; Description: "{cm:CreateDesktopIcon}"; GroupDescription: "{cm:AdditionalIcons}"; Flags: unchecked

[Files]
Source: "{#SourceDir}\*"; DestDir: "{app}"; Flags: ignoreversion recursesubdirs createallsubdirs

[Icons]
Name: "{group}\WinzerAI"; Filename: "{app}\WinzerAI.exe"
Name: "{autodesktop}\WinzerAI"; Filename: "{app}\WinzerAI.exe"; Tasks: desktopicon

[Run]
Filename: "{app}\WinzerAI.exe"; Description: "{cm:LaunchProgram,WinzerAI}"; Flags: nowait postinstall skipifsilent

[Code]
// Dateien einer älteren Fassung, die es in der neuen nicht mehr gibt, sollen nicht liegen bleiben. Gelöscht wird nur, was die
// Dateiliste der alten Fassung nennt und die der neuen nicht. Den Ordner nie pauschal leeren: Der Benutzer darf ihn frei
// wählen, darin können eigene Dateien oder Spielstände liegen.
const
  FileList = 'dateien.txt';

var
  OldFiles: TArrayOfString;

function IsOwnPath(const Name: String): Boolean;
begin
  Result := (Name <> '') and (Name[1] <> '\') and (Pos('..', Name) = 0) and (Pos(':', Name) = 0) and (Pos('/', Name) = 0);
end;

function Contains(const List: TArrayOfString; const Name: String): Boolean;
var
  I: Integer;
begin
  Result := False;
  for I := 0 to GetArrayLength(List) - 1 do
    if CompareText(List[I], Name) = 0 then
    begin
      Result := True;
      Exit;
    end;
end;

procedure RemoveOutdatedFiles;
var
  NewFiles: TArrayOfString;
  I: Integer;
  Folder: String;
begin
  if not LoadStringsFromFile(ExpandConstant('{app}\') + FileList, NewFiles) then Exit;
  if GetArrayLength(NewFiles) = 0 then Exit;
  for I := 0 to GetArrayLength(OldFiles) - 1 do
    if IsOwnPath(OldFiles[I]) and not Contains(NewFiles, OldFiles[I]) then
    begin
      Log('Veraltet, wird entfernt: ' + OldFiles[I]);
      DeleteFile(ExpandConstant('{app}\') + OldFiles[I]);
      // RemoveDir entfernt nur leere Ordner
      Folder := ExtractFileDir(OldFiles[I]);
      while Folder <> '' do
      begin
        if not RemoveDir(ExpandConstant('{app}\') + Folder) then Break;
        Folder := ExtractFileDir(Folder);
      end;
    end;
end;

procedure CurStepChanged(CurStep: TSetupStep);
begin
  // Die alte Liste lesen, bevor die neue sie überschreibt; aufräumen erst, wenn alles kopiert ist
  if CurStep = ssInstall then
  begin
    if not LoadStringsFromFile(ExpandConstant('{app}\') + FileList, OldFiles) then SetArrayLength(OldFiles, 0);
  end
  else if CurStep = ssPostInstall then
    RemoveOutdatedFiles;
end;
