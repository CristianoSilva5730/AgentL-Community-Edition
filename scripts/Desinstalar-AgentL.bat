@echo off
setlocal EnableExtensions
cd /d "%~dp0"

net session >nul 2>&1
if errorlevel 1 (
    echo.
    echo Este script precisa ser executado como Administrador.
    echo Clique com o botao direito e escolha "Executar como administrador".
    pause
    exit /b 1
)

set "APP_HOME=%ProgramFiles%\AgentL"
set "DATA_HOME=%ProgramData%\AgentL"
set "SERVICE_UTILS=%APP_HOME%\Service-Utils.ps1"
if not exist "%SERVICE_UTILS%" set "SERVICE_UTILS=%~dp0Service-Utils.ps1"

echo.
echo Parando e removendo o servico AgentL Worker...
powershell -NoProfile -ExecutionPolicy Bypass -File "%SERVICE_UTILS%" -Action stop -AppHome "%APP_HOME%"
powershell -NoProfile -ExecutionPolicy Bypass -File "%SERVICE_UTILS%" -Action remove -AppHome "%APP_HOME%"

echo.
choice /C SN /N /M "Deseja remover tambem os dados e logs em %DATA_HOME%? [S/N] "
if errorlevel 2 goto keepdata
if errorlevel 1 goto removedata

:removedata
if exist "%DATA_HOME%" (
    echo Removendo dados e logs...
    rmdir /S /Q "%DATA_HOME%"
)
goto removeapp

:keepdata
echo Mantendo dados e logs em %DATA_HOME%.

:removeapp
powershell -NoProfile -ExecutionPolicy Bypass -Command "$folder = [Environment]::GetFolderPath('CommonPrograms') + '\AgentL'; Remove-Item ([Environment]::GetFolderPath('CommonDesktopDirectory') + '\AgentL.lnk') -Force -ErrorAction SilentlyContinue; Remove-Item $folder -Recurse -Force -ErrorAction SilentlyContinue" >nul 2>&1

if exist "%APP_HOME%" (
    echo Removendo arquivos do aplicativo...
    attrib -R -S -H "%APP_HOME%" /S /D >nul 2>&1
    rmdir /S /Q "%APP_HOME%"
)

echo.
echo Desinstalacao concluida.
echo Aplicativo: %APP_HOME%
echo Dados: %DATA_HOME%
pause
exit /b 0
