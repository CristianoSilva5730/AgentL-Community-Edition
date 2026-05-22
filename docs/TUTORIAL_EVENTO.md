# Tutorial: criando um evento do zero

Este exemplo cria um evento cíclico que lê duas tags e grava no SQL.

## 1. Defina o objetivo

Antes de mexer no JSON, escreva a regra em português técnico:

> A cada 5 segundos, ler `Temperatura` e `Contador` e gravar na tabela `AgentL_Demo_Eventos` com data/hora do evento.

Essa frase vira o mapa da mina. Sem ela, a configuração começa a virar um painel com fio sem identificação.

## 2. Configure o gatilho

```json
"trigger": {
  "type": "cyclic",
  "pollingIntervalMs": 5000,
  "delayMs": 0
}
```

## 3. Configure as tags

```json
"dataTags": [
  {
    "tagId": "[PLC_DEMO]DB100,REAL0",
    "alias": "Temperatura",
    "addressMode": "legacy_siemens",
    "accessName": "PLC_DEMO",
    "legacyAddress": "DB100,REAL0"
  },
  {
    "tagId": "[PLC_DEMO]DB100,INT4",
    "alias": "Contador",
    "addressMode": "legacy_siemens",
    "accessName": "PLC_DEMO",
    "legacyAddress": "DB100,INT4"
  }
]
```

## 4. Mapeie as colunas SQL

```json
"columnMapping": [
  { "targetColumn": "ID", "sourceType": "auto_increment" },
  { "targetColumn": "DataEvento", "sourceType": "event_timestamp" },
  { "targetColumn": "Temperatura", "sourceType": "tag_value", "sourceAlias": "Temperatura" },
  { "targetColumn": "Contador", "sourceType": "tag_value", "sourceAlias": "Contador" },
  { "targetColumn": "Origem", "sourceType": "static", "staticValue": "DEMO" }
]
```

## 5. Valide

Na interface desktop:

1. Abra a configuração.
2. Teste as tags.
3. Salve.
4. Inicie o worker.
5. Acompanhe logs e fila.

## 6. Erros comuns

| Sintoma | Causa provável | Correção |
|---|---|---|
| Evento não dispara | `isActive` falso ou gatilho mal configurado. | Ativar evento e revisar `trigger`. |
| Valor não aparece | Alias diferente entre `dataTags` e `columnMapping`. | Conferir `sourceAlias`. |
| Fila cresce | SQL indisponível ou permissão insuficiente. | Testar `connectionString` e permissões. |
| Tag falha | NodeId/browse path incompatível. | Testar tag pela interface e ajustar modo de endereço. |
