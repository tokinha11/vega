@echo off
setlocal
cd /d "%~dp0.."
set "fx=%SystemRoot%\Microsoft.NET\Framework64\v4.0.30319"
set "winmd=%SystemRoot%\System32\WinMetadata"
set "runtime=%SystemRoot%\Microsoft.NET\assembly\GAC_MSIL\System.Runtime\v4.0_4.0.0.0__b03f5f7f11d50a3a"
set "scratch=%TEMP%\Vega.Overlay.%RANDOM%.%RANDOM%"
mkdir "%scratch%" || exit /b 1
"%fx%\csc.exe" /nologo /target:exe /langversion:5 /codepage:65001 /out:"%scratch%\OverlayTests.exe" ^
 /lib:"%fx%\WPF" /reference:WindowsBase.dll,PresentationCore.dll,PresentationFramework.dll,System.Xaml.dll,System.Security.dll,System.Drawing.dll ^
 /reference:"%runtime%\System.Runtime.dll","%fx%\System.Runtime.WindowsRuntime.dll" ^
 /reference:"%winmd%\Windows.Foundation.winmd","%winmd%\Windows.Globalization.winmd","%winmd%\Windows.Graphics.winmd","%winmd%\Windows.Media.winmd","%winmd%\Windows.Storage.winmd" ^
 tests\OverlayTests.cs tests\OverlayDictationTests.cs tests\MemoryResolutionTest.cs src\DictationSession.cs src\MicrophoneCapture.cs src\WhisperTranscriber.cs src\Overlay.cs src\ChatRetry.cs src\LuzChat.cs src\LuzDictation.cs src\MessageEditing.cs src\ReplyVersions.cs src\MarkdownReply.cs src\ReplyCopy.cs src\PanelResize.cs src\PanelSizeStore.cs src\OrbPlacement.cs src\OrbPositionStore.cs src\ScreenSelection.cs src\Orb.cs src\SettingsWindow.cs src\Conversation.cs src\HistoryDatabase.cs src\HistoryStore.cs src\HistoryWindow.cs src\MemoryStore.cs src\MemoryCommand.cs src\MemoryComparison.cs src\MemoriesWindow.cs src\MemoryResolutionWindow.cs src\SemanticSearch.cs
set "result=%errorlevel%"
if not "%result%"=="0" goto cleanup
if /i "%~1"=="preview" goto preview
"%scratch%\OverlayTests.exe" "%scratch%"
set "result=%errorlevel%"
if not "%result%"=="0" goto cleanup
rem Build the production app in scratch, leaving the installed/running app and repo bin untouched.
call :production
set "result=%errorlevel%"
:cleanup
rmdir /s /q "%scratch%"
if errorlevel 1 exit /b 1
exit /b %result%

:preview
echo Native fixture preview. Press Esc or click Cerrar in Vega to exit.
"%scratch%\OverlayTests.exe" "%scratch%" preview
set "result=%errorlevel%"
goto cleanup

:production
mkdir "%scratch%\src" "%scratch%\embeddings" || exit /b 1
copy build.cmd "%scratch%\" >nul || exit /b 1
copy src\*.cs "%scratch%\src\" >nul || exit /b 1
copy embeddings\runtime.config "%scratch%\embeddings\" >nul || exit /b 1
pushd "%scratch%" || exit /b 1
call build.cmd
set "buildResult=%errorlevel%"
popd
if not "%buildResult%"=="0" exit /b %buildResult%
if not exist "%scratch%\bin\Vega.exe" exit /b 1
echo Production build: passed.
exit /b 0
