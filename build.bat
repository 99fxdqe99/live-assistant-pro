@echo off
chcp 65001 >nul
echo Building LiveAssistantPro.exe ...
set CSC=C:\Windows\Microsoft.NET\Framework64\v4.0.30319\csc.exe
set WPF=C:\Windows\Microsoft.NET\Framework64\v4.0.30319\WPF
set WINRT=C:\Windows\System32\WinMetadata
"%CSC%" /nologo /target:winexe /optimize+ /win32icon:"%~dp0src\app.ico" /out:"%~dp0LiveAssistantPro.exe" /r:"%WPF%\PresentationFramework.dll" /r:"%WPF%\PresentationCore.dll" /r:"%WPF%\WindowsBase.dll" /r:System.Xaml.dll /r:System.Drawing.dll /r:System.Windows.Forms.dll /r:System.Web.Extensions.dll /r:System.Net.Http.dll /r:C:\Windows\Microsoft.NET\Framework64\v4.0.30319\System.Runtime.dll /r:C:\Windows\Microsoft.NET\Framework64\v4.0.30319\System.Runtime.WindowsRuntime.dll /r:"%WINRT%\Windows.Media.winmd" /r:"%WINRT%\Windows.Graphics.winmd" /r:"%WINRT%\Windows.Storage.winmd" /r:"%WINRT%\Windows.Globalization.winmd" /r:"%WINRT%\Windows.Foundation.winmd" "%~dp0src\LiveAssistantPro.cs"
if %errorlevel% equ 0 (
  echo Build succeeded: LiveAssistantPro.exe
) else (
  echo Build failed!
  exit /b 1
)