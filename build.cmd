@echo off
setlocal
cd /d "%~dp0"

set CSC=C:\Windows\Microsoft.NET\Framework64\v4.0.30319\csc.exe

"%CSC%" /nologo /target:winexe /platform:x64 /optimize+ /out:dist\GTA6Launcher.exe ^
 /win32icon:gta6.ico /win32manifest:src\app.manifest ^
 /r:System.dll /r:System.Core.dll /r:System.Drawing.dll /r:System.Windows.Forms.dll ^
 /r:System.Web.Extensions.dll /r:System.IO.Compression.dll /r:System.IO.Compression.FileSystem.dll ^
 /r:Microsoft.VisualBasic.dll ^
 /r:Microsoft.Web.WebView2.Core.dll /r:Microsoft.Web.WebView2.WinForms.dll ^
 /resource:ui\index.html,res.ui.index.html ^
 /resource:gta6.ico,res.gta6.ico ^
 /resource:Microsoft.Web.WebView2.Core.dll,res.Microsoft.Web.WebView2.Core.dll ^
 /resource:Microsoft.Web.WebView2.WinForms.dll,res.Microsoft.Web.WebView2.WinForms.dll ^
 /resource:WebView2Loader.dll,res.WebView2Loader.dll ^
 src\Program.cs

if errorlevel 1 (
  echo BUILD FAILED
  exit /b 1
)
echo BUILD OK
for %%F in (dist\GTA6Launcher.exe) do echo %%F  %%~zF bytes
endlocal
