@echo off
setlocal enabledelayedexpansion
cd /d "%~dp0"

set "FW=%WINDIR%\Microsoft.NET\Framework64\v4.0.30319"
if not exist "%FW%\csc.exe" set "FW=%WINDIR%\Microsoft.NET\Framework\v4.0.30319"
if not exist "%FW%\csc.exe" (
  echo Couldn't find the C# compiler that comes with Windows.
  pause
  exit /b 1
)
set "CSC=%FW%\csc.exe"
set "MAN="
if exist "MoonClock.manifest" set "MAN=/win32manifest:MoonClock.manifest"
set "REFS=/r:System.dll /r:System.Drawing.dll /r:System.Windows.Forms.dll /r:System.Core.dll /lib:"%FW%\WPF" /r:UIAutomationClient.dll /r:UIAutomationTypes.dll /r:WindowsBase.dll"

rem Windows Runtime references, needed for "what's playing"
set "WINRT="
for %%f in ("%WINDIR%\System32\WinMetadata\*.winmd") do set "WINRT=!WINRT! /r:"%%f""
for %%d in (System.Runtime.dll System.Runtime.InteropServices.WindowsRuntime.dll) do (
  if exist "%FW%\%%d" set "WINRT=!WINRT! /r:"%FW%\%%d""
)

rem Ask the running clock to close so it can restore icons and the taskbar, then force it if needed
tasklist /fi "imagename eq MoonClock.exe" | find /i "MoonClock.exe" >nul && (
  taskkill /im MoonClock.exe >nul 2>&1
  timeout /t 2 >nul
  taskkill /im MoonClock.exe /f >nul 2>&1
)

echo Building Moon Clock with "what's playing"...
"%CSC%" /nologo /target:winexe /optimize+ /define:MEDIA /win32icon:moon.ico %MAN% /out:MoonClock.exe %REFS% !WINRT! MoonClock.cs Sky.cs Taskbar.cs Wallpaper.cs Snow.cs SnowFun.cs SnowFun2.cs SnowFun3.cs SnowFun4.cs SnowFun5.cs SnowFun6.cs SnowFun7.cs SnowFun13.cs SnowFun14.cs SnowFun15.cs SnowFun16.cs SnowFun17.cs SnowFun18.cs SnowFun19.cs SnowFun20.cs SnowFun21.cs SnowFun22.cs SnowFun23.cs SnowFun24.cs SnowFun25.cs > build-log.txt 2>&1
if errorlevel 1 (
  echo.
  echo That version didn't build on this PC. Building without "what's playing" instead...
  echo The reason was saved to build-log.txt in this folder.
  "%CSC%" /nologo /target:winexe /optimize+ /win32icon:moon.ico %MAN% /out:MoonClock.exe %REFS% MoonClock.cs Sky.cs Taskbar.cs Wallpaper.cs Snow.cs SnowFun.cs SnowFun2.cs SnowFun3.cs SnowFun4.cs SnowFun5.cs SnowFun6.cs SnowFun7.cs SnowFun13.cs SnowFun14.cs SnowFun15.cs SnowFun16.cs SnowFun17.cs SnowFun18.cs SnowFun19.cs SnowFun20.cs SnowFun21.cs SnowFun22.cs SnowFun23.cs SnowFun24.cs SnowFun25.cs
  if errorlevel 1 (
    echo.
    echo The build failed. Please open an issue at github.com/mayank-singh-io/Nightfall-Desktop/issues with a screenshot of this window.
    pause
    exit /b 1
  )
)

echo.
echo Done! Starting Moon Clock...
start "" "%~dp0MoonClock.exe"
timeout /t 3 >nul
