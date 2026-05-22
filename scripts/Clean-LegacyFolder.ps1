param(
    [Parameter(Mandatory = $true)]
    [string]$LegacyRoot,
    [string]$BackupRoot = ""
)

$ErrorActionPreference = 'Stop'

Write-Host "Limpando artefatos legados em $LegacyRoot" -ForegroundColor Cyan

if (-not [string]::IsNullOrWhiteSpace($BackupRoot)) {
    New-Item -ItemType Directory -Path $BackupRoot -Force | Out-Null
    $stamp = Get-Date -Format 'yyyyMMdd_HHmmss'
    $zipPath = Join-Path $BackupRoot "AgentL_Legado_$stamp.zip"
    Compress-Archive -Path (Join-Path $LegacyRoot '*') -DestinationPath $zipPath -Force
    Write-Host "Backup gerado em: $zipPath" -ForegroundColor Yellow
}

$pathsToRemove = @(
    'build',
    'dist',
    'src\__pycache__',
    'src\logs',
    'src\config\config - Copia.json',
    'msodbcsql (1).msi',
    'AgenteL_Event_Manager.spec',
    'AgenteL_GUI.spec',
    'AgenteL_OPC_Client.spec',
    'AgenteL_SQL_Writer.spec',
    'AgenteL_Unified.spec',
    'opc_service.spec',
    'sql_service.spec',
    'build_dlls.bat',
    'exec_service.bat',
    'src\test_opc_server.py',
    'src\events_failed',
    'src\events_pending',
    'src\events_processed'
)

foreach ($relative in $pathsToRemove) {
    $target = Join-Path $LegacyRoot $relative
    if (Test-Path $target) {
        Remove-Item $target -Recurse -Force
        Write-Host "Removido: $target"
    }
}

Get-ChildItem -Path $LegacyRoot -Recurse -Include *.pyc,*.pyo | Remove-Item -Force -ErrorAction SilentlyContinue
Write-Host 'Limpeza concluída.' -ForegroundColor Green
