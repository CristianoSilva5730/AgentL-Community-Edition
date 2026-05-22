@echo off
setlocal EnableExtensions
cd /d "%~dp0"

echo ==================================================
echo Verificacao de ambiente do AgentL
echo ==================================================

dotnet --list-sdks >nul 2>&1
if errorlevel 1 (
    echo [FALHA] Nenhum .NET SDK foi encontrado.
    echo Instale o .NET SDK x64 antes de publicar este projeto.
    exit /b 1
)

echo [OK] .NET SDK encontrado.
for /f "delims=" %%i in ('dotnet --list-sdks') do echo     %%i

where powershell >nul 2>&1
if errorlevel 1 (
    echo [FALHA] PowerShell nao foi encontrado.
    exit /b 1
)

echo [OK] PowerShell encontrado.

if not exist "%~dp0..\src\AgentL.Worker\AgentL.Worker.csproj" (
    echo [FALHA] Projeto do worker nao encontrado.
    exit /b 1
)
if not exist "%~dp0..\src\AgentL.Desktop\AgentL.Desktop.csproj" (
    echo [FALHA] Projeto desktop nao encontrado.
    exit /b 1
)

echo [OK] Estrutura do projeto localizada.
exit /b 0
