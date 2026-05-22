# Matriz de portabilidade do legado

| Recurso legado | Situação na nova base | Observação |
|---|---|---|
| Configuração OPC/SQL | Portado | Estrutura atual em `agentL` |
| Eventos complexos | Portado | `tag_change`, `multiple_tags`, `cyclic`, `time_based` |
| Data tags | Portado | Edição por JSON assistido |
| Column mapping | Portado | Inclui `static`, `event_timestamp`, `tag_value`, `calculation` |
| Fila local | Portado e melhorado | SQLite no lugar de arquivos JSON |
| Interface de edição | Portado em formato simplificado | Menos bonita que a antiga, mais previsível |
| Diagnóstico leve | Portado | Status, validação, fila, logs |
| Serviço Windows | Preparado | Inno + `sc.exe` |
| Importação do config legado | Portado | GUI e PowerShell |
| Teste sem OPC real | Portado | `mock://` |
| Login administrativo | Pendente | Pode virar segunda fase |
| Diagnóstico profundo de ODBC | Pendente | Vale virar utilitário separado |
| Ferramentas duplicadas do legado | Eliminadas | Specs, caches e builds velhos |
