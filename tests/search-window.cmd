@echo off
setlocal
cd /d "%~dp0.."
set "fx=%SystemRoot%\Microsoft.NET\Framework64\v4.0.30319"
set "speech=%SystemRoot%\Microsoft.NET\assembly\GAC_MSIL\System.Speech\v4.0_4.0.0.0__31bf3856ad364e35"
set "scratch=%TEMP%\Vega.SearchWindow.%RANDOM%.%RANDOM%"
mkdir "%scratch%" || exit /b 1
"%fx%\csc.exe" /nologo /target:exe /langversion:5 /codepage:65001 /main:SearchWindowTests /out:"%scratch%\SearchWindowTests.exe" ^
 /lib:"%fx%\WPF","%speech%" /reference:WindowsBase.dll,PresentationCore.dll,PresentationFramework.dll,System.Xaml.dll,System.Speech.dll,System.Windows.Forms.dll,System.Drawing.dll,System.Security.dll ^
 tests\SearchWindowTests.cs src\*.cs
set "result=%errorlevel%"
if not "%result%"=="0" goto cleanup
"%scratch%\SearchWindowTests.exe" "%scratch%"
set "result=%errorlevel%"
:cleanup
rmdir /s /q "%scratch%"
if errorlevel 1 exit /b 1
exit /b %result%
