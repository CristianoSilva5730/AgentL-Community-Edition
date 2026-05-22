# Motor de fórmulas do AgentL

O campo **Origem = formula** permite calcular o valor a ser enviado ao SQL no momento do disparo do evento.

## Valores suportados

- `event_timestamp`
- `event_timestamp_utc`
- `now`
- `now_utc`
- `event_id`
- `target_table`
- alias de tags cadastradas no evento

## Funções suportadas

- `add_minutes(valor, minutos)`
- `add_hours(valor, horas)`
- `add_days(valor, dias)`
- `concat(valor1, valor2, ...)`
- `upper(valor)`
- `lower(valor)`
- `coalesce(valor1, valor2, ...)`

## Exemplos

### Ajustar hora do evento para 3 minutos antes

`add_minutes(event_timestamp,-3)`

### Somar duas tags

`PesoBruto + Tara`

### Converter milímetros para metros

`Comprimento / 1000`

### Texto composto

`concat('PARADA_', event_id)`

### Texto em maiúsculas

`upper(StatusTexto)`

### Usar primeiro valor não nulo

`coalesce(Lote, 'SEM_LOTE')`

## Observações

- Fórmulas numéricas continuam compatíveis com a lógica anterior.
- Para data e hora, prefira `add_minutes`, `add_hours` e `add_days`.
- Alias de tags são tratados sem diferenciação entre maiúsculas e minúsculas.

## Novos tokens de tempo

- `event_timestamp`: horário efetivo do evento, respeitando a fonte de tempo configurada no gatilho
- `system_timestamp`: horário operacional do sistema (UTC-3)
- `plc_timestamp`: horário reconstruído a partir das tags de relógio do PLC

## Exemplos

- `add_minutes(event_timestamp,-3)`
- `add_minutes(plc_timestamp,-3)`
- `coalesce(plc_timestamp, event_timestamp)`
