@echo off
setlocal
cd /d "%~dp0"
set "fx=%SystemRoot%\Microsoft.NET\Framework64\v4.0.30319"
set "winmd=%SystemRoot%\System32\WinMetadata"
set "runtime=%SystemRoot%\Microsoft.NET\assembly\GAC_MSIL\System.Runtime\v4.0_4.0.0.0__b03f5f7f11d50a3a"
set "speech=%SystemRoot%\Microsoft.NET\assembly\GAC_MSIL\System.Speech\v4.0_4.0.0.0__31bf3856ad364e35"
if not exist bin mkdir bin
"%fx%\csc.exe" /nologo /target:winexe /optimize+ /codepage:65001 /out:bin\Vega.exe ^
 /lib:"%fx%\WPF","%speech%" /reference:WindowsBase.dll,PresentationCore.dll,PresentationFramework.dll,System.Xaml.dll,System.Speech.dll,System.Windows.Forms.dll,System.Drawing.dll,System.Security.dll ^
 /reference:"%runtime%\System.Runtime.dll","%fx%\System.Runtime.WindowsRuntime.dll" ^
 /reference:"%winmd%\Windows.Foundation.winmd","%winmd%\Windows.Globalization.winmd","%winmd%\Windows.Graphics.winmd","%winmd%\Windows.Media.winmd","%winmd%\Windows.Storage.winmd" ^
 src\*.cs
if errorlevel 1 exit /b %errorlevel%
copy /y embeddings\runtime.config bin\Vega.exe.config >nul
exit /b %errorlevel%
