@echo off
rem Release build without test code, then Dist\Scrapbook-<version>-Setup.exe (+ .sha256) with the Creaps Installer.
rem creaps-pack: %CREAPS_PACK%, or ..\CreapsInstaller\Dist\creaps-pack.exe (run CreapsInstaller\Package.cmd once).
rem Google Drive backup: the OAuth client is embedded from %CREAPS_GOOGLE_OAUTH% or ..\_Brand\client_secret_*.json
rem (see package.log: "Google client: embedded" / "not found").
setlocal
cd /d "%~dp0"
if exist Dist\publish rmdir /s /q Dist\publish
dotnet publish Scrapbook.csproj -c Release -o Dist\publish -p:NoTests=true -p:DebugType=none -nologo > package.log 2>&1 || goto failed
set "PACK=%CREAPS_PACK%"
if "%PACK%"=="" set "PACK=%~dp0..\CreapsInstaller\Dist\creaps-pack.exe"
if not exist "%PACK%" (echo creaps-pack.exe not found. Run CreapsInstaller\Package.cmd first. & goto failed)
"%PACK%" Installer\manifest.json --out Dist >> package.log 2>&1 || goto failed
echo OK: Dist folder
goto end
:failed
echo FAILED - see package.log
:end
if "%~1"=="" pause
