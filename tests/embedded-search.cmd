@echo off
setlocal
cd /d "%~dp0.."
set "fx=%SystemRoot%\Microsoft.NET\Framework64\v4.0.30319"
set "scratch=%TEMP%\VegaEmbeddedSearchTests-%RANDOM%-%RANDOM%"
mkdir "%scratch%\fake" || exit /b 1
"%fx%\csc.exe" /nologo /target:exe /langversion:5 /codepage:65001 /reference:System.Security.dll /out:"%scratch%\EmbeddedSearchTests.exe" src\Settings.cs src\HistoryDatabase.cs src\HistoryStore.cs src\MemoryStore.cs src\VectorIndex.cs src\EmbeddedSearch.cs tests\EmbeddedSearchTests.cs
set "result=%errorlevel%"
if not "%result%"=="0" goto cleanup
"%fx%\csc.exe" /nologo /target:library /langversion:5 /define:FAKE_GEMMA /out:"%scratch%\fake\Vega.Gemma.dll" tests\EmbeddedSearchTests.cs
set "result=%errorlevel%"
if not "%result%"=="0" goto cleanup
pushd "%scratch%\fake"
"%scratch%\EmbeddedSearchTests.exe" "%scratch%" missing
set "result=%errorlevel%"
popd
if not "%result%"=="0" goto cleanup
copy /y "%scratch%\fake\Vega.Gemma.dll" "%scratch%\Vega.Gemma.dll" >nul
set "result=%errorlevel%"
if not "%result%"=="0" goto cleanup
"%scratch%\EmbeddedSearchTests.exe" "%scratch%"
set "result=%errorlevel%"
:cleanup
rmdir /s /q "%scratch%"
if errorlevel 1 exit /b 1
exit /b %result%
