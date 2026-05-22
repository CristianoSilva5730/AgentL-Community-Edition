# Confiabilidade do AgentL

## Proteções implementadas

- Relógio PLC com sincronismo periódico e relógio interno estimado entre sincronizações.
- Cooldown para tags inválidas, sem endereço ou com falha de resolução.
- Reconexão automática da sessão OPC em caso de `BadNotConnected`, `BadSessionClosed`, `BadConnectionClosed` e falhas equivalentes.
- Serviço do Windows configurado com reinício automático após falhas.

## Configurações relevantes

```json
"worker": {
  "plcClockSyncSeconds": 15,
  "plcClockMaxAgeSeconds": 120,
  "invalidTagRetrySeconds": 60,
  "opcReadErrorRetrySeconds": 10
}
```

## Estratégia do relógio PLC

1. O worker lê as tags de ano, mês, dia, hora, minuto e segundo do PLC.
2. O horário do PLC é guardado como base.
3. Entre as sincronizações, o worker calcula o horário estimado usando o relógio local do Windows.
4. Se a sincronização falhar, o worker usa o relógio estimado enquanto a base ainda estiver dentro do limite de validade.

## Estratégia para tags inválidas

- Tag sem endereço ou sem resolução OPC não é consultada em loop contínuo.
- O worker registra o problema e aplica um cooldown antes da próxima tentativa.
- Isso evita alto consumo de CPU, excesso de log e travamentos aparentes da interface.
