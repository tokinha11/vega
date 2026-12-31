@echo off
setlocal
cd /d "%~dp0.."
set "fx=%SystemRoot%\Microsoft.NET\Framework64\v4.0.30319"
set "scratch=%TEMP%\VegaDictationTests-%RANDOM%-%RANDOM%"
mkdir "%scratch%" || exit /b 1
"%fx%\csc.exe" /nologo /target:exe /platform:x64 /langversion:5 /codepage:65001 /out:"%scratch%\DictationTests.exe" src\WhisperTranscriber.cs src\Dictation*.cs src\Microphone*.cs tests\Dictation*.cs
set "result=%errorlevel%"
if not "%result%"=="0" goto cleanup
"%scratch%\DictationTests.exe"
set "result=%errorlevel%"
:cleanup
rmdir /s /q "%scratch%"
if errorlevel 1 exit /b 1
exit /b %result%
