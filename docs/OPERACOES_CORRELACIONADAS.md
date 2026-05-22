# Operações correlacionadas no SQL

Esta base adiciona a fundação para eventos que não apenas inserem uma linha nova, mas também atualizam uma linha já existente.

## Operações suportadas

- `insert`: insere uma nova linha
- `update`: atualiza linha existente localizada por critérios
- `close_open`: atalho semântico para `update`
- `upsert`: tenta atualizar e, se não achar registro, insere

## Ideia central

O evento continua lendo tags e montando os valores do payload, mas agora também pode informar como localizar a linha que deve ser atualizada.

## Exemplo de início/fim

### Evento de início

```json
{
  "eventId": "InicioEventoDemo",
  "targetTable": "EventoDemo",
  "persistence": {
    "operationType": "insert"
  },
  "columnMapping": [
    { "targetColumn": "Maquina", "sourceType": "static", "staticValue": "DEMO" },
    { "targetColumn": "HoraInicio", "sourceType": "event_timestamp" },
    { "targetColumn": "Status", "sourceType": "static", "staticValue": "ABERTO" }
  ]
}
```

### Evento de fim

```json
{
  "eventId": "FimEventoDemo",
  "targetTable": "EventoDemo",
  "persistence": {
    "operationType": "close_open",
    "limitToSingleRow": true,
    "orderBy": "ID DESC",
    "matchCriteria": [
      { "targetColumn": "Maquina", "sourceType": "static", "staticValue": "DEMO" },
      { "targetColumn": "Status", "sourceType": "static", "staticValue": "ABERTO" }
    ]
  },
  "columnMapping": [
    { "targetColumn": "HoraFim", "sourceType": "event_timestamp" },
    { "targetColumn": "Status", "sourceType": "static", "staticValue": "FECHADO" }
  ]
}
```

## Campos novos

### `persistence.operationType`
Tipo da operação SQL.

### `persistence.matchCriteria`
Lista de colunas usadas no `WHERE` da atualização. Cada item pode vir de:
- `static`
- `tag_value`
- `event_id`
- `event_timestamp`

### `persistence.limitToSingleRow`
Quando `true`, atualiza só o registro mais recente encontrado.

### `persistence.orderBy`
Ordenação usada para escolher o registro quando `limitToSingleRow` estiver ativo.

### `persistence.insertIfNotFound`
Quando `true`, se a atualização não localizar linha alguma, o sistema faz insert.

## Observação

Nesta etapa a fundação do motor SQL já está pronta no back-end. A interface visual específica para configurar `operationType` e `matchCriteria` ainda pode ser refinada na próxima etapa.
