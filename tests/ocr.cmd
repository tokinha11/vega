@echo off
setlocal
cd /d "%~dp0.."
set "fx=%SystemRoot%\Microsoft.NET\Framework64\v4.0.30319"
set "winmd=%SystemRoot%\System32\WinMetadata"
set "runtime=%SystemRoot%\Microsoft.NET\assembly\GAC_MSIL\System.Runtime\v4.0_4.0.0.0__b03f5f7f11d50a3a"
set "scratch=%TEMP%\Vega.Ocr.%RANDOM%.%RANDOM%"
mkdir "%scratch%" || exit /b 1
"%fx%\csc.exe" /nologo /target:exe /langversion:5 /codepage:65001 /out:"%scratch%\OcrTests.exe" ^
 /lib:"%fx%\WPF" /reference:WindowsBase.dll,PresentationCore.dll,PresentationFramework.dll,System.Xaml.dll,System.Drawing.dll ^
 /reference:"%runtime%\System.Runtime.dll","%fx%\System.Runtime.WindowsRuntime.dll" ^
 /reference:"%winmd%\Windows.Foundation.winmd","%winmd%\Windows.Globalization.winmd","%winmd%\Windows.Graphics.winmd","%winmd%\Windows.Media.winmd","%winmd%\Windows.Storage.winmd" ^
 tests\OcrTests.cs src\ScreenSelection.cs
set "result=%errorlevel%"
if not "%result%"=="0" goto cleanup
"%scratch%\OcrTests.exe"
set "result=%errorlevel%"
:cleanup
rmdir /s /q "%scratch%"
if errorlevel 1 exit /b 1
exit /b %result%
