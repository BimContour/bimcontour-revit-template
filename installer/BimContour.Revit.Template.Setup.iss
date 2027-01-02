; BimContour Revit Template - standalone per-user installer (Inno Setup).
;
; Installs the working host from this repository for every supported Revit version (2022-2027):
; the Sample, Ribbon Settings and ParameterChecker reference modules (including the shared typed-operation example), the MCP bridge and the MCP stdio server. No production
; modules are included. The payload lives in its own folder and uses its own manifest identity, so
; it does not overwrite a BimContour.Revit production installation.
;
; Input layout prepared by tooling/release/stage-addin.ps1 and the release workflow:
;
;   dist\
;     Revit2022\BimContour.Revit.Template.addin
;     Revit2022\BimContour.Revit.Template\BimContour.Revit.Host.dll + modules + docs-for-user\...
;     ...
;     Revit2027\...
;     McpServer\BimContour.Revit.Mcp.Server.exe + dependencies
;
; Build:
;   ISCC.exe /DMyAppVersion=1.2.3 BimContour.Revit.Template.Setup.iss

#ifndef MyAppVersion
  #define MyAppVersion "0.0.0"
#endif

[Setup]
AppId={{647B4BE3-0A00-4A16-B59C-01D34BBED025}
AppName=BimContour Revit Template
AppVersion={#MyAppVersion}
AppVerName=BimContour Revit Template {#MyAppVersion}
AppPublisher=BimContour
AppPublisherURL=https://github.com/BimContour/bimcontour-revit-template
AppSupportURL=https://github.com/BimContour/bimcontour-revit-template/issues
DefaultDirName={userappdata}\Autodesk\Revit\Addins
DisableDirPage=yes
DisableProgramGroupPage=yes
OutputDir=release
OutputBaseFilename=BimContour.Revit.Template.Setup-{#MyAppVersion}
Compression=lzma2
SolidCompression=yes
PrivilegesRequired=lowest
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible
SetupLogging=yes
ShowLanguageDialog=auto

[Languages]
Name: "russian"; MessagesFile: "compiler:Languages\Russian.isl"
Name: "english"; MessagesFile: "compiler:Default.isl"

[Files]
; Each manifest is relative to its year folder and points one level down into the isolated payload.
Source: "dist\Revit2022\BimContour.Revit.Template.addin"; DestDir: "{app}\2022"; Flags: ignoreversion
Source: "dist\Revit2022\BimContour.Revit.Template\*"; DestDir: "{app}\2022\BimContour.Revit.Template"; Flags: ignoreversion recursesubdirs createallsubdirs
Source: "dist\Revit2023\BimContour.Revit.Template.addin"; DestDir: "{app}\2023"; Flags: ignoreversion
Source: "dist\Revit2023\BimContour.Revit.Template\*"; DestDir: "{app}\2023\BimContour.Revit.Template"; Flags: ignoreversion recursesubdirs createallsubdirs
Source: "dist\Revit2024\BimContour.Revit.Template.addin"; DestDir: "{app}\2024"; Flags: ignoreversion
Source: "dist\Revit2024\BimContour.Revit.Template\*"; DestDir: "{app}\2024\BimContour.Revit.Template"; Flags: ignoreversion recursesubdirs createallsubdirs
Source: "dist\Revit2025\BimContour.Revit.Template.addin"; DestDir: "{app}\2025"; Flags: ignoreversion
Source: "dist\Revit2025\BimContour.Revit.Template\*"; DestDir: "{app}\2025\BimContour.Revit.Template"; Flags: ignoreversion recursesubdirs createallsubdirs
Source: "dist\Revit2026\BimContour.Revit.Template.addin"; DestDir: "{app}\2026"; Flags: ignoreversion
Source: "dist\Revit2026\BimContour.Revit.Template\*"; DestDir: "{app}\2026\BimContour.Revit.Template"; Flags: ignoreversion recursesubdirs createallsubdirs
Source: "dist\Revit2027\BimContour.Revit.Template.addin"; DestDir: "{app}\2027"; Flags: ignoreversion
Source: "dist\Revit2027\BimContour.Revit.Template\*"; DestDir: "{app}\2027\BimContour.Revit.Template"; Flags: ignoreversion recursesubdirs createallsubdirs

; The stdio server is shipped for every year. McpMainViewModel.ResolveServerPath looks for this
; folder next to the deployed host, and copies that year-specific executable path to the client.
Source: "dist\McpServer\*"; DestDir: "{app}\2022\BimContour.Revit.Template\BimContour.Revit.Mcp.Server"; Flags: ignoreversion recursesubdirs createallsubdirs
Source: "dist\McpServer\*"; DestDir: "{app}\2023\BimContour.Revit.Template\BimContour.Revit.Mcp.Server"; Flags: ignoreversion recursesubdirs createallsubdirs
Source: "dist\McpServer\*"; DestDir: "{app}\2024\BimContour.Revit.Template\BimContour.Revit.Mcp.Server"; Flags: ignoreversion recursesubdirs createallsubdirs
Source: "dist\McpServer\*"; DestDir: "{app}\2025\BimContour.Revit.Template\BimContour.Revit.Mcp.Server"; Flags: ignoreversion recursesubdirs createallsubdirs
Source: "dist\McpServer\*"; DestDir: "{app}\2026\BimContour.Revit.Template\BimContour.Revit.Mcp.Server"; Flags: ignoreversion recursesubdirs createallsubdirs
Source: "dist\McpServer\*"; DestDir: "{app}\2027\BimContour.Revit.Template\BimContour.Revit.Mcp.Server"; Flags: ignoreversion recursesubdirs createallsubdirs

[Registry]
Root: HKCU; Subkey: "Software\BimContour\RevitTemplate"; ValueType: string; ValueName: "InstallerVersion"; ValueData: "{#MyAppVersion}"; Flags: uninsdeletekey

; Remove files left by an older template build (or by upgrading the installer). The payload and
; manifest identity are private to this installer, so production installations are not touched.
[UninstallDelete]
Type: filesandordirs; Name: "{app}\2022\BimContour.Revit.Template"
Type: filesandordirs; Name: "{app}\2023\BimContour.Revit.Template"
Type: filesandordirs; Name: "{app}\2024\BimContour.Revit.Template"
Type: filesandordirs; Name: "{app}\2025\BimContour.Revit.Template"
Type: filesandordirs; Name: "{app}\2026\BimContour.Revit.Template"
Type: filesandordirs; Name: "{app}\2027\BimContour.Revit.Template"
Type: dirifempty; Name: "{app}\2022"
Type: dirifempty; Name: "{app}\2023"
Type: dirifempty; Name: "{app}\2024"
Type: dirifempty; Name: "{app}\2025"
Type: dirifempty; Name: "{app}\2026"
Type: dirifempty; Name: "{app}\2027"
