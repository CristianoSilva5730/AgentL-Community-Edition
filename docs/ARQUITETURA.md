# Arquitetura

O AgentL é dividido em três blocos principais.

## 1. Core

Projeto: `src/AgentL.Core`

Responsável por:

- Modelos de configuração.
- Validação de configuração.
- Resolução de tags OPC.
- Montagem de payload SQL.
- Fila SQLite.
- Escrita no SQL Server.

## 2. Worker

Projeto: `src/AgentL.Worker`

Responsável por:

- Rodar como serviço Windows.
- Conectar no OPC UA.
- Avaliar gatilhos.
- Capturar valores das tags.
- Enfileirar eventos localmente.
- Despachar a fila para o SQL.
- Registrar logs operacionais.

## 3. Desktop

Projeto: `src/AgentL.Desktop`

Responsável por:

- Editar eventos.
- Testar tags.
- Iniciar/parar worker.
- Visualizar logs e status.
- Apoiar diagnóstico local.

## Fluxo de dados

```text
1. Worker conecta no OPC UA.
2. Worker avalia os eventos ativos.
3. Quando um gatilho dispara, o worker lê as tags configuradas.
4. O Core monta o payload.
5. O evento entra na fila SQLite.
6. O despachante tenta gravar no SQL Server.
7. Em falha, o registro permanece na fila para nova tentativa.
```

## Por que existe uma fila local?

Porque ambiente industrial não é laboratório perfumado: rede oscila, servidor reinicia, banco fica indisponível e o processo não espera. A fila SQLite evita perda imediata de evento quando o SQL não está disponível.
