@echo off
setlocal
cd /d "%~dp0.."
set "fx=%SystemRoot%\Microsoft.NET\Framework64\v4.0.30319"
set "scratch=%TEMP%\VegaMemoriesTests-%RANDOM%-%RANDOM%"
mkdir "%scratch%" || exit /b 1
"%fx%\csc.exe" /nologo /target:exe /langversion:5 /codepage:65001 /out:"%scratch%\MemoryTests.exe" ^
 /lib:"%fx%\WPF" /reference:WindowsBase.dll,PresentationCore.dll,PresentationFramework.dll,System.Xaml.dll,System.Security.dll ^
 tests\MemoryTests.cs tests\MemoryResolutionTest.cs src\HistoryDatabase.cs src\MemoryStore.cs src\MemoriesWindow.cs src\MemoryCommand.cs src\MemoryComparison.cs src\MemoryResolutionWindow.cs
set "result=%errorlevel%"
if not "%result%"=="0" goto cleanup
"%scratch%\MemoryTests.exe" "%scratch%"
set "result=%errorlevel%"
:cleanup
rmdir /s /q "%scratch%"
if errorlevel 1 exit /b 1
exit /b %result%
