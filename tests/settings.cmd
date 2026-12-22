@echo off
setlocal
cd /d "%~dp0.."
set "fx=%SystemRoot%\Microsoft.NET\Framework64\v4.0.30319"
set "scratch=%TEMP%\VegaSettingsTests-%RANDOM%-%RANDOM%"
mkdir "%scratch%" || exit /b 1
"%fx%\csc.exe" /nologo /target:exe /langversion:5 /codepage:65001 /out:"%scratch%\SettingsTests.exe" src\Settings.cs tests\SettingsTests.cs
set "result=%errorlevel%"
if not "%result%"=="0" goto cleanup
"%scratch%\SettingsTests.exe" "%scratch%"
set "result=%errorlevel%"
:cleanup
if exist "%scratch%\SettingsTests.exe" del "%scratch%\SettingsTests.exe"
rmdir /s /q "%scratch%"
if errorlevel 1 exit /b 1
exit /b %result%
