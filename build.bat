@echo off
rem ---------------------------------------------------------------
rem  QUB Essentials - build script
rem  Uses the C# compiler that ships with Windows (.NET Framework 4.x).
rem  No SDK, Visual Studio or NuGet needed.
rem
rem    build.bat              -> dist\QUBEssentials.exe
rem    build.bat snapshots    -> also renders website screenshots into docs\assets
rem ---------------------------------------------------------------
setlocal
cd /d "%~dp0"

set FW=%WINDIR%\Microsoft.NET\Framework64\v4.0.30319
set CSC=%FW%\csc.exe
if not exist "%CSC%" (
  echo [error] C# compiler not found at %CSC%
  echo         Enable ".NET Framework 4.8 Advanced Services" in Windows Features.
  exit /b 1
)

if not exist dist mkdir dist

set COMMON=/nologo /target:winexe /platform:x64 /optimize+ /codepage:65001 /lib:"%FW%\WPF" ^
 /r:PresentationFramework.dll /r:PresentationCore.dll /r:WindowsBase.dll /r:System.Xaml.dll ^
 /r:System.Management.dll /r:System.Drawing.dll /r:Microsoft.CSharp.dll /r:System.Core.dll /r:System.Xml.dll ^
 /resource:src\Ui\Theme.xaml,Qub.Theme.xaml /resource:src\Ui\MainWindow.xaml,Qub.MainWindow.xaml ^
 /win32icon:src\app.ico

echo Building dist\QUBEssentials.exe ...
"%CSC%" %COMMON% /win32manifest:src\app.manifest /out:dist\QUBEssentials.exe /recurse:src\*.cs
if errorlevel 1 exit /b 1

if /i "%1"=="snapshots" (
  echo Rendering screenshots into docs\assets ...
  rem A copy without the admin manifest, so screenshots render without a UAC prompt.
  "%CSC%" %COMMON% /out:dist\snapshot.exe /recurse:src\*.cs
  if errorlevel 1 exit /b 1
  dist\snapshot.exe --snapshot docs\assets
  del dist\snapshot.exe
)

echo Done.
