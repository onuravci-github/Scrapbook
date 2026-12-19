@echo off
rem Scrapbook - double-click to build. Output: App\Scrapbook.exe  Log: build.log
rem Works while the app is running: the running exe/dll are renamed to *.old first.
rem Google Drive backup: the OAuth client is embedded from %CREAPS_GOOGLE_OAUTH% or ..\_Brand\client_secret_*.json
rem (GoogleClient.targets, generated under obj\, never in the repo). Without it the Drive option is hidden.
setlocal
cd /d "%~dp0"
set "OUT=%~dp0App"
set "LOG=%~dp0build.log"

echo Building Scrapbook...
echo [%date% %time%] Build.cmd > "%LOG%"

if exist "%OUT%\Scrapbook.exe" (
  del /q "%OUT%\Scrapbook.old.exe" "%OUT%\Scrapbook.old.dll" >nul 2>&1
  ren "%OUT%\Scrapbook.exe" "Scrapbook.old.exe" >nul 2>&1
  ren "%OUT%\Scrapbook.dll" "Scrapbook.old.dll" >nul 2>&1
)

dotnet publish "%~dp0Scrapbook.csproj" -c Release -o "%OUT%" -p:DebugType=none -nologo %* >> "%LOG%" 2>&1
if errorlevel 1 goto fail

echo.
echo DONE: %OUT%\Scrapbook.exe
echo [%date% %time%] DONE >> "%LOG%"
endlocal
timeout /t 4 >nul 2>&1
exit /b 0

:fail
rem build failed: put the previous exe back
if not exist "%OUT%\Scrapbook.exe" if exist "%OUT%\Scrapbook.old.exe" ren "%OUT%\Scrapbook.old.exe" "Scrapbook.exe" >nul 2>&1
if not exist "%OUT%\Scrapbook.dll" if exist "%OUT%\Scrapbook.old.dll" ren "%OUT%\Scrapbook.old.dll" "Scrapbook.dll" >nul 2>&1
echo.
echo ERROR: build failed. Details: build.log
echo [%date% %time%] ERROR >> "%LOG%"
endlocal
pause
exit /b 1
