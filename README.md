# AgentL Community Edition

**Ponte OPC UA → SQL Server com fila local em SQLite, interface desktop e serviço Windows.**

O AgentL nasceu para resolver um problema comum em automação industrial: capturar sinais OPC UA, transformar esses sinais em eventos confiáveis e registrar os dados em SQL mesmo quando a rede, o banco ou o servidor OPC resolvem tirar um cochilo técnico. 🛰️

Esta edição foi limpa para compartilhamento com a comunidade: sem dados de planta, sem senhas, sem nomes pessoais e com configuração de exemplo em modo `mock://` para testes de bancada.

## Para que serve

- Ler tags OPC UA de CLPs, supervisórios ou gateways industriais.
- Disparar eventos por mudança de tag, múltiplas condições, ciclo fixo ou horário.
- Montar payloads SQL a partir de tags, valores fixos, timestamp e fórmulas simples.
- Guardar os eventos primeiro em uma fila SQLite local.
- Enviar a fila para SQL Server com tentativa posterior em caso de falha.
- Rodar como serviço Windows e permitir operação pela interface desktop.

## Arquitetura em poucas linhas

```text
OPC UA / Mock
     │
     ▼
AgentL.Worker ──► fila local SQLite ──► SQL Server
     │
     └── logs e diagnóstico

AgentL.Desktop ──► edição de configuração, testes de tags e acompanhamento
```

## Estrutura do projeto

| Pasta/arquivo | Função |
|---|---|
| `src/AgentL.Core` | Modelos, validação, fila SQLite, montagem SQL e utilitários compartilhados. |
| `src/AgentL.Worker` | Serviço Windows responsável por ler OPC, enfileirar eventos e despachar para SQL. |
| `src/AgentL.Desktop` | Interface WinForms para configurar eventos, testar tags e acompanhar logs. |
| `scripts` | Scripts de publicação, instalação, inicialização e desinstalação. |
| `packaging/inno` | Script para gerar instalador com Inno Setup. |
| `examples` | Configurações de exemplo seguras para bancada e implantação. |
| `docs` | Guias didáticos de instalação, configuração, segurança e solução de problemas. |

## Começo rápido para desenvolvedor

Pré-requisito: **.NET SDK 8 x64** instalado no Windows.

```powershell
# 1. Verificar ambiente
.\scripts\Verificar-Ambiente.bat

# 2. Publicar desktop e worker
.\scripts\Publish.ps1

# 3. Instalar como administrador
.\scripts\Instalar-AgentL.bat
```

Depois da instalação:

- Aplicativo: `C:\Program Files\AgentL`
- Dados: `%ProgramData%\AgentL`
- Configuração ativa: `%ProgramData%\AgentL\config.json`
- Logs: `%ProgramData%\AgentL\logs`
- Fila local: `%ProgramData%\AgentL\data\queue.db`

## Começo rápido para teste seguro

O arquivo `src/AgentL.Worker/appsettings.template.json` vem em modo seguro:

- `opc.serverUrl`: `mock://bancada`
- Evento de demonstração: desativado por padrão
- SQL Server: exemplo local, sem usuário e senha

Para fazer um teste completo:

1. Copie `examples/appsettings.demo.mock.json` para `%ProgramData%\AgentL\config.json`.
2. Ajuste a `connectionString` para um SQL Server de teste.
3. Abra o AgentL Desktop.
4. Valide a configuração.
5. Inicie o worker.
6. Confira a fila e os logs.

## Documentação principal

- [`docs/ARQUITETURA.md`](docs/ARQUITETURA.md)
- [`docs/CONFIABILIDADE.md`](docs/CONFIABILIDADE.md)
- [`docs/FORMULAS.md`](docs/FORMULAS.md)
- [`docs/LICENCA.md`](docs/LICENCA.md)
- [`docs/OPERACOES_CORRELACIONADAS.md`](docs/OPERACOES_CORRELACIONADAS.md)
- [`docs/PORTING_MATRIX.md`](docs/PORTING_MATRIX.md)
- [`docs/SEGURANCA_E_PRIVACIDADE.md`](docs/SEGURANCA_E_PRIVACIDADE.md)
- [`docs/TUTORIAL_EVENTO.md`](docs/TUTORIAL_EVENTO.md)

## Licença

Este projeto é distribuído sob a licença **MIT**. Consulte o arquivo [`LICENSE`](LICENSE) para mais detalhes.

Isso permite uso, cópia, modificação e distribuição do projeto, desde que o aviso de copyright e a licença sejam mantidos.

