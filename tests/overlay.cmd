@echo off
setlocal
cd /d "%~dp0.."
set "fx=%SystemRoot%\Microsoft.NET\Framework64\v4.0.30319"
set "scratch=%TEMP%\Vega.Overlay.%RANDOM%.%RANDOM%"
mkdir "%scratch%" || exit /b 1
"%fx%\csc.exe" /nologo /target:exe /langversion:5 /codepage:65001 /out:"%scratch%\OverlayTests.exe" ^
 /lib:"%fx%\WPF" /reference:WindowsBase.dll,PresentationCore.dll,PresentationFramework.dll,System.Xaml.dll ^
 tests\OverlayTests.cs src\Overlay.cs src\Orb.cs src\SettingsWindow.cs src\Conversation.cs
set "result=%errorlevel%"
if not "%result%"=="0" goto cleanup
"%scratch%\OverlayTests.exe"
set "result=%errorlevel%"
:cleanup
if exist "%scratch%\OverlayTests.exe" del "%scratch%\OverlayTests.exe"
rd "%scratch%" || echo No se pudo eliminar: "%scratch%" >&2
exit /b %result%
