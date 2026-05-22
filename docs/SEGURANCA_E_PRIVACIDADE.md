# Segurança e privacidade

Este pacote foi preparado para compartilhamento público, mas toda publicação precisa de uma revisão final.

## O que não deve ir para repositório público

- `config.json` real.
- Strings de conexão reais.
- IPs internos.
- Nomes de servidores.
- Nomes de plantas, linhas ou equipamentos sensíveis.
- Logs de produção.
- Bancos SQLite reais, como `queue.db`.
- Prints com rede, usuário, domínio ou caminho interno.
- Senhas, tokens, chaves de API e certificados.

## Arquivos que devem ficar só como exemplo

- `src/AgentL.Worker/appsettings.template.json`
- `examples/appsettings.demo.mock.json`
- `examples/appsettings.sqlserver.example.json`

## Antes de postar no LinkedIn ou GitHub

Rode uma busca por termos sensíveis:

```powershell
Select-String -Path .\* -Pattern "Password=|User ID=|Server=|opc.tcp://|192.168|10.|172.16|@" -Recurse
```

Revise manualmente os resultados. Ferramenta nenhuma substitui olho de dono.

## Banco de dados

Para produção, prefira:

- Usuário SQL com permissão mínima necessária.
- Banco dedicado.
- Permissão controlada para criar tabela/coluna.
- Backup da configuração.
- Logs com retenção definida.

## Serviço Windows

O serviço deve rodar com uma conta adequada ao ambiente. Evite conta administrativa quando uma conta de serviço limitada resolver.
