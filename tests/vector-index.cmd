@echo off
setlocal
cd /d "%~dp0.."
set "fx=%SystemRoot%\Microsoft.NET\Framework64\v4.0.30319"
set "scratch=%TEMP%\VegaVectorIndexTests-%RANDOM%-%RANDOM%"
mkdir "%scratch%" || exit /b 1
"%fx%\csc.exe" /nologo /target:exe /langversion:5 /codepage:65001 /reference:System.Security.dll /out:"%scratch%\VectorIndexTests.exe" src\Settings.cs src\HistoryDatabase.cs src\HistoryStore.cs src\MemoryStore.cs src\VectorIndex.cs tests\VectorIndexTests.cs
set "result=%errorlevel%"
if not "%result%"=="0" goto cleanup
"%scratch%\VectorIndexTests.exe" "%scratch%"
set "result=%errorlevel%"
:cleanup
rmdir /s /q "%scratch%"
if errorlevel 1 exit /b 1
exit /b %result%
