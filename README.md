# Rhythmia

Bot de Discord em português que transforma o perfil de **osu!standard** em cards:
habilidades, evolução, comparação entre jogadores e recomendação de mapas.

![Os seis cards do Rhythmia](docs/cards.jpg)

## Comandos

| Comando | O que mostra |
| --- | --- |
| `/cadastrar usuario_osu` | Associa seu usuário do osu! à sua conta do Discord. A resposta é privada. |
| `/perfil [usuario]` | Estilo de jogo, nível de cada habilidade e confiança da análise. |
| `/overview [usuario]` | Rankings, PP, precisão, estilo e marcos das melhores jogadas. |
| `/skills [usuario]` | Radar de habilidades, pontos fortes e jogadas das últimas 24 horas. |
| `/recomendar [usuario] [foco] [estrelas_max] [mods] [treinar]` | Até cinco mapas com duração, BPM e estimativas, e um botão para abrir cada um. |
| `/evolucao [usuario]` | Linha do tempo do overall e de cada habilidade. |
| `/comparar usuario [outro]` | Duas pessoas lado a lado. Sem `outro`, compara com você. |

- `usuario` é uma menção do Discord, e a pessoa precisa estar cadastrada. Sem menção,
  vale o seu cadastro.
- O cadastro não prova que a conta do osu! é de quem cadastrou.
- `/recomendar` pode ser usado uma vez a cada 30 segundos por pessoa. O `foco` pode ser
  evoluir, farmar PP ou conforto, `mods` aceita NM, HR, DT ou EZ, e `treinar` prioriza uma
  habilidade.
- "Top X%" é relativo aos jogadores analisados pela API, não a todos os do osu!.

## Como rodar

Você precisa do SDK do .NET 10, de um bot criado no
[Discord Developer Portal](https://discord.com/developers/applications) e de uma
[chave da API](https://www.skillset-analyzer.com/developers).

1. Crie `src/Rhythmia/appsettings.Local.json`, que o Git ignora:

   ```json
   {
     "DiscordToken": "SEU_TOKEN",
     "OsuApiKey": "SUA_CHAVE"
   }
   ```

2. Convide o bot com os escopos `bot` e `applications.commands` e as permissões de ver
   canais, enviar mensagens e anexar arquivos. Ele não precisa de Administrador nem de
   intents privilegiados.
3. Na raiz do repositório:

   ```sh
   dotnet run --project src/Rhythmia
   ```

Os comandos são registrados quando o bot conecta. O registro global pode demorar a
aparecer; em desenvolvimento, use `DISCORD_GUILD_ID` para registrar na hora em um servidor.

## Configuração

Variáveis de ambiente têm prioridade sobre `appsettings.Local.json`, que tem prioridade
sobre `appsettings.json`. Nos arquivos, todos os valores são texto ou `null`.

| Variável | Campo JSON | Padrão | Descrição |
| --- | --- | --- | --- |
| `DISCORD_TOKEN` | `DiscordToken` | | Token do bot. Obrigatório. |
| `OSU_API_KEY` | `OsuApiKey` | | Chave da API. O bot inicia sem ela, mas os termos da API a exigem para bots. |
| `SQLITE_PATH` | `SqlitePath` | `data/rhythmia.db` | Caminho do banco, relativo ao diretório de execução. |
| `CACHE_TTL_SECONDS` | `CacheTtlSeconds` | `300` | Validade do cache das respostas da API. |
| `IMAGE_CACHE_DAYS` | `ImageCacheDays` | `60` | Dias sem uso até uma imagem ser apagada. |
| `IMAGE_CACHE_MAX_MB` | `ImageCacheMaxMb` | `2048` | Tamanho máximo das imagens em disco, em MB. |
| `DISCORD_GUILD_ID` | `DiscordGuildId` | | Servidor de desenvolvimento, para registro imediato. |

Nunca coloque o token ou a chave em arquivos versionados. O bot não lê `.env`
automaticamente, e o arquivo local não entra na publicação: em produção, use variáveis
de ambiente.

## Produção

```sh
dotnet publish src/Rhythmia --configuration Release --runtime linux-x64 --self-contained false --output publish
dotnet publish/Rhythmia.dll
```

- **Linux:** use uma distribuição com glibc (não Alpine) e instale fontes, como
  `fonts-dejavu-core` no Ubuntu.
- **Dados:** aponte `SQLITE_PATH` para um volume persistente e faça backup do banco. Ele
  guarda o ID do Discord, o nome no osu! e a duração e o BPM dos mapas recomendados.
- **Imagens:** capas e fotos ficam em `covers` e `avatars`, ao lado do banco. Não precisam
  de backup, porque o bot baixa tudo de novo.
- **Instâncias:** rode só uma por banco e por token.

## Uso da API

A [API do skillset!analyzer](https://osu-api.animefootballtcg.store/docs) tem um limite de
consultas, compartilhado por todos os usuários do bot. Para economizar:

- evolução e recomendações ficam em cache por 30 minutos; o resto, por `CACHE_TTL_SECONDS`;
- duração e BPM ficam no SQLite por 90 dias e servem para todos os jogadores;
- consultas iguais e simultâneas viram uma só;
- com o limite esgotado, o bot mostra o último resultado, de até 24 horas, e avisa a idade
  dos dados.

## Desenvolvimento

```sh
dotnet build Rhythmia.sln
dotnet test Rhythmia.sln
```

Os testes usam respostas simuladas e bancos temporários: não precisam de token, chave
nem conexão.

```text
src/Rhythmia/
  Api/            Contratos, cliente HTTP, cache e limite da API
  Cards/          Desenho dos cards com SkiaSharp
  Commands/       Comandos do Discord e download de imagens
  Configuration/  Leitura e validação das configurações
  Persistence/    Cadastros e dados de mapas no SQLite, imagens em disco
  Profiles/       Cadastro e seleção de perfil
tests/Rhythmia.Tests/
```

## Créditos

Habilidades, histórico e recomendações vêm do
[skillset!analyzer](https://www.skillset-analyzer.com), feito por Iyako. O uso é não
comercial, conforme os [termos do site](https://www.skillset-analyzer.com/terms).

Dados, capas e fotos do osu! pertencem aos seus donos. O Rhythmia não é afiliado ao osu!, à
ppy Pty Ltd nem ao skillset!analyzer.
