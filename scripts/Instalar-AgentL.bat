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

set "ROOT=%~dp0.."
set "STAGE=%ROOT%\publish\stage"
set "APP_HOME=%ProgramFiles%\AgentL"
set "DATA_HOME=%ProgramData%\AgentL"
set "SERVICE_UTILS=%ROOT%\scripts\Service-Utils.ps1"

if not exist "%STAGE%\desktop\AgentL.Desktop.exe" (
    echo.
    echo A pasta publish\stage nao existe ou esta incompleta.
    echo Vou verificar o ambiente e tentar publicar agora.
    call "%ROOT%\scripts\Verificar-Ambiente.bat"
    if errorlevel 1 (
        echo.
        echo O ambiente nao esta pronto para publicar.
        echo Instale o .NET SDK x64 e tente novamente.
        pause
        exit /b 1
    )

    powershell -NoProfile -ExecutionPolicy Bypass -File "%ROOT%\scripts\Publish.ps1"
    if errorlevel 1 (
        echo.
        echo Falha ao executar o Publish.ps1.
        pause
        exit /b 1
    )
)

if not exist "%STAGE%\worker\AgentL.Worker.exe" (
    echo.
    echo Nao encontrei o AgentL.Worker.exe em publish\stage\worker.
    echo A publicacao ficou incompleta.
    pause
    exit /b 1
)

if not exist "%STAGE%\desktop\AgentL.Desktop.exe" (
    echo.
    echo Nao encontrei o AgentL.Desktop.exe em publish\stage\desktop.
    echo A publicacao ficou incompleta.
    pause
    exit /b 1
)

echo.
echo Preparando ambiente antigo...
powershell -NoProfile -ExecutionPolicy Bypass -File "%SERVICE_UTILS%" -Action stop -AppHome "%APP_HOME%"

echo.
echo Criando pastas de dados...
if not exist "%DATA_HOME%" mkdir "%DATA_HOME%"
if not exist "%DATA_HOME%\data" mkdir "%DATA_HOME%\data"
if not exist "%DATA_HOME%\logs" mkdir "%DATA_HOME%\logs"

echo.
echo Copiando arquivos para "%APP_HOME%"...
if not exist "%APP_HOME%" mkdir "%APP_HOME%"
if not exist "%APP_HOME%\desktop" mkdir "%APP_HOME%\desktop"
if not exist "%APP_HOME%\worker" mkdir "%APP_HOME%\worker"

robocopy "%STAGE%\desktop" "%APP_HOME%\desktop" /MIR /R:2 /W:1 /NFL /NDL /NJH /NJS /NP >nul
if errorlevel 8 (
    echo Falha ao copiar os arquivos do desktop.
    pause
    exit /b 1
)

robocopy "%STAGE%\worker" "%APP_HOME%\worker" /MIR /R:2 /W:1 /NFL /NDL /NJH /NJS /NP >nul
if errorlevel 8 (
    echo Falha ao copiar os arquivos do worker.
    pause
    exit /b 1
)

copy /Y "%ROOT%\scripts\Iniciar-AgentL.bat" "%APP_HOME%\Iniciar-AgentL.bat" >nul
copy /Y "%ROOT%\scripts\Desinstalar-AgentL.bat" "%APP_HOME%\Desinstalar-AgentL.bat" >nul
copy /Y "%ROOT%\scripts\Service-Utils.ps1" "%APP_HOME%\Service-Utils.ps1" >nul

if not exist "%DATA_HOME%\config.json" (
    if exist "%APP_HOME%\worker\appsettings.template.json" (
        copy /Y "%APP_HOME%\worker\appsettings.template.json" "%DATA_HOME%\config.json" >nul
    )
)

echo.
echo Registrando servico do worker...
powershell -NoProfile -ExecutionPolicy Bypass -File "%SERVICE_UTILS%" -Action install -AppHome "%APP_HOME%"
if errorlevel 1 (
    echo Falha ao registrar o servico.
    pause
    exit /b 1
)

powershell -NoProfile -ExecutionPolicy Bypass -File "%SERVICE_UTILS%" -Action start -AppHome "%APP_HOME%"

echo.
echo Criando atalhos...
powershell -NoProfile -ExecutionPolicy Bypass -Command "$folder = [Environment]::GetFolderPath('CommonPrograms') + '\AgentL'; if (!(Test-Path $folder)) { New-Item -ItemType Directory -Path $folder | Out-Null }; $ws = New-Object -ComObject WScript.Shell; $s = $ws.CreateShortcut([Environment]::GetFolderPath('CommonDesktopDirectory') + '\AgentL.lnk'); $s.TargetPath = '%APP_HOME%\desktop\AgentL.Desktop.exe'; $s.IconLocation = '%APP_HOME%\desktop\Assets\Icons\agentl.ico'; $s.WorkingDirectory = '%APP_HOME%\desktop'; $s.Save(); $s = $ws.CreateShortcut($folder + '\AgentL.lnk'); $s.TargetPath = '%APP_HOME%\desktop\AgentL.Desktop.exe'; $s.IconLocation = '%APP_HOME%\desktop\Assets\Icons\agentl.ico'; $s.WorkingDirectory = '%APP_HOME%\desktop'; $s.Save(); $s = $ws.CreateShortcut($folder + '\Desinstalar AgentL.lnk'); $s.TargetPath = '%APP_HOME%\Desinstalar-AgentL.bat'; $s.IconLocation = '%APP_HOME%\desktop\Assets\Icons\agentl.ico'; $s.WorkingDirectory = '%APP_HOME%'; $s.Save()" >nul 2>&1

echo.
echo Instalacao concluida.
echo Aplicativo: %APP_HOME%
echo Dados e logs: %DATA_HOME%
if exist "%APP_HOME%\desktop\AgentL.Desktop.exe" start "" "%APP_HOME%\desktop\AgentL.Desktop.exe"
pause
exit /b 0
