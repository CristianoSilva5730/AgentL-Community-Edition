@echo off
setlocal EnableExtensions
cd /d "%~dp0"

set "APP_HOME=%ProgramFiles%\AgentL"
if exist "%~dp0..\publish\stage\desktop\AgentL.Desktop.exe" set "APP_HOME=%~dp0..\publish\stage"
if exist "%~dp0desktop\AgentL.Desktop.exe" set "APP_HOME=%~dp0"

echo.
echo Tentando iniciar o servico AgentL Worker...
if exist "%APP_HOME%\Service-Utils.ps1" (
    powershell -NoProfile -ExecutionPolicy Bypass -File "%APP_HOME%\Service-Utils.ps1" -Action start -AppHome "%APP_HOME%" >nul 2>&1
) else (
    sc start "AgentL Worker" >nul 2>&1
)

if exist "%APP_HOME%\desktop\AgentL.Desktop.exe" (
    pushd "%APP_HOME%\desktop" >nul
    start "" "%APP_HOME%\desktop\AgentL.Desktop.exe"
    popd >nul
    exit /b 0
)

echo Nao encontrei o AgentL.Desktop.exe.
echo Verifique a instalacao em "%ProgramFiles%\AgentL" ou rode o Instalar-AgentL.bat.
pause
exit /b 1
