# Build the native x64 Explorer adapter in a separate developer-shell process.
$ErrorActionPreference = 'Stop'
$vswhere = Join-Path ${env:ProgramFiles(x86)} 'Microsoft Visual Studio\Installer\vswhere.exe'
$vs = & $vswhere -latest -products '*' -requires Microsoft.VisualStudio.Component.VC.Tools.x86.x64 -property installationPath
if (!$vs) { throw 'Install the Visual C++ x64 tools and a Windows SDK.' }
Import-Module "$vs\Common7\Tools\Microsoft.VisualStudio.DevShell.dll"
Enter-VsDevShell -VsInstallPath $vs -SkipAutomaticLocation -DevCmdArguments '-arch=x64 -host_arch=x64' | Out-Null
Set-Location -LiteralPath $PSScriptRoot
New-Item -ItemType Directory -Path bin -Force | Out-Null
$flags = @('/nologo','/std:c++17','/utf-8','/EHsc','/O2','/MT','/W4','/WX','/guard:cf')
$libs = @('ole32.lib','shell32.lib','user32.lib','advapi32.lib','gdi32.lib','uuid.lib')
& rc.exe /nologo /fo bin\Explorer.res Explorer.rc
if ($LASTEXITCODE) { throw 'Shell icon compilation failed.' }
& cl.exe @flags /LD Explorer.cpp /Fobin\Explorer.obj /Febin\FreeRAR.Shell.dll bin\Explorer.res @libs /link /guard:cf /DEF:Explorer.def
if ($LASTEXITCODE) { throw 'Explorer adapter compilation failed.' }
& cl.exe @flags /wd4191 Tests.cpp /Fobin\Tests.obj /Febin\MenuTests.exe @libs shlwapi.lib /link /guard:cf
if ($LASTEXITCODE) { throw 'Explorer test build failed.' }
& .\bin\MenuTests.exe
if ($LASTEXITCODE) { throw 'Explorer menu verification failed.' }
