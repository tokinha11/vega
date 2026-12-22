@echo off
setlocal
cd /d "%~dp0.."
set "fx=%SystemRoot%\Microsoft.NET\Framework64\v4.0.30319"
set "scratch=%TEMP%\Vega.LocalChat.%RANDOM%.%RANDOM%"
mkdir "%scratch%" || exit /b 1
"%fx%\csc.exe" /nologo /target:exe /langversion:5 /codepage:65001 /out:"%scratch%\LocalChatTests.exe" tests\LocalChatTests.cs src\LocalChat.cs
set "result=%errorlevel%"
if not "%result%"=="0" goto cleanup
"%scratch%\LocalChatTests.exe"
set "result=%errorlevel%"
:cleanup
if exist "%scratch%\LocalChatTests.exe" del "%scratch%\LocalChatTests.exe"
rd "%scratch%" || echo No se pudo eliminar: "%scratch%" >&2
exit /b %result%
