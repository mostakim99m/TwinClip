@echo off
rem Builds TwinClip.exe with the C# compiler that ships inside Windows. No SDK, no Visual Studio.
cd /d "%~dp0"
set CSC=%WINDIR%\Microsoft.NET\Framework64\v4.0.30319\csc.exe
if not exist "%CSC%" set CSC=%WINDIR%\Microsoft.NET\Framework\v4.0.30319\csc.exe
if not exist "%CSC%" echo .NET Framework 4.8 was not found.& exit /b 1
if not exist out mkdir out
rem The version comes from VERSION at the top of the repository (two parts, such as 2.1).
set /p VER=<..\VERSION
> out\AppVersion.cs echo [assembly: System.Reflection.AssemblyVersion("%VER%.0.0")] namespace TwinClip { static class AppInfo { public const string Version = "%VER%"; } }
"%CSC%" /nologo /codepage:65001 /optimize+ /target:winexe /platform:anycpu /out:out\TwinClip.exe /win32manifest:app.manifest /win32icon:twinclip.ico /r:System.dll /r:System.Core.dll /r:System.Drawing.dll /r:System.Windows.Forms.dll /r:System.Security.dll Core.cs Qr.cs Store.cs Ui.cs Keys.cs App.cs out\AppVersion.cs
if errorlevel 1 (del out\AppVersion.cs & exit /b 1)
del out\AppVersion.cs
copy /y TwinClip.exe.config out\ >nul
echo Done: %~dp0out\TwinClip.exe
