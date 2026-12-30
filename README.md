# Rhythmia

Bot de Discord em português para perfis e habilidades de **osu!standard**, usando
.NET 10, Discord.Net, SQLite e SkiaSharp. Não exige login individual do osu! e
não utiliza endpoints `/me`.

## Pré-requisitos

- SDK .NET 10 para compilar; runtime .NET 10 para executar uma publicação.
- Aplicação com bot no [Discord Developer Portal](https://discord.com/developers/applications).
- Acesso HTTPS ao Discord, à API e, opcionalmente, a `a.ppy.sh` para avatares
  e `assets.ppy.sh` para capas de beatmaps.
- No Linux, fontes instaladas (por exemplo, DejaVu Sans / `fonts-dejavu-core`
  no Ubuntu). O projeto inclui `SkiaSharp.NativeAssets.Linux.NoDependencies`
  para renderização nativa sem dependência de fontconfig. Use Linux com glibc;
  Alpine/musl não é o alvo desta configuração.

## Configuração

O bot lê `appsettings.json` e `appsettings.Local.json` no diretório da aplicação.
Para desenvolvimento, edite `src/Rhythmia/appsettings.Local.json`, ignorado pelo Git;
o build copia esse arquivo para o diretório de saída. As variáveis de ambiente têm
precedência sobre o arquivo local, que por sua vez prevalece sobre `appsettings.json`.
Os valores dos arquivos JSON devem ser strings ou `null`. Se o arquivo local ainda não
existir, crie-o com este formato e substitua o valor pelo token do bot:

```json
{
  "DiscordToken": "SEU_TOKEN"
}
```

| Variável | Campo JSON | Descrição |
| --- | --- | --- |
| `DISCORD_TOKEN` | `DiscordToken` | Obrigatório: token do bot. |
| `OSU_API_KEY` | `OsuApiKey` | Opcional: chave enviada exclusivamente no cabeçalho `X-API-Key` da API. |
| `SQLITE_PATH` | `SqlitePath` | Caminho do banco; padrão `data/rhythmia.db`, relativo ao diretório de execução. |
| `CACHE_TTL_SECONDS` | `CacheTtlSeconds` | Expiração do cache em segundos; inteiro positivo, padrão `300`. |
| `IMAGE_CACHE_DAYS` | `ImageCacheDays` | Dias sem uso até uma imagem ser apagada do disco; padrão `60`. |
| `IMAGE_CACHE_MAX_MB` | `ImageCacheMaxMb` | Tamanho máximo das imagens em disco, em MB; padrão `2048`. |
| `DISCORD_GUILD_ID` | `DiscordGuildId` | Opcional: ID do servidor de desenvolvimento para registro imediato dos comandos. Sem ele, registro global. |

Nunca adicione token ou chave ao código, ao README, ao `appsettings.json` compartilhado
ou ao controle de versão. O arquivo local é copiado para o diretório de build, mas
não para a publicação; em produção, prefira variáveis de ambiente ou um gerenciador
de segredos. O bot não carrega arquivos `.env` automaticamente. O SQLite guarda
**somente o ID do Discord, o nome cadastrado do osu! e a duração e o BPM dos mapas
recomendados**, não credenciais.

### Registro dos comandos

1. Crie o bot no Developer Portal e configure seu token no arquivo local ou no ambiente.
2. Na instalação OAuth2, selecione os escopos `bot` e `applications.commands`.
3. Conceda permissões para visualizar canais, enviar mensagens, inserir links
   (embeds) e anexar arquivos; não é necessário conceder Administrador.
4. Convide o bot ao servidor e execute-o. Ele registra os sete comandos ao
   conectar. Comandos globais podem demorar para aparecer; use
   `DISCORD_GUILD_ID` durante desenvolvimento. Ao trocar entre registros de
   servidor e globais, remova comandos antigos no Discord se aparecerem duplicados.

Não são necessários intents privilegiados nem acesso ao conteúdo das mensagens.

## Executar e testar

Na raiz do repositório, com o arquivo local ou as variáveis configuradas:

```sh
dotnet restore Rhythmia.sln
dotnet build Rhythmia.sln --configuration Release
dotnet test Rhythmia.sln
dotnet run --project src/Rhythmia --configuration Release
```

Para publicar no Linux x64:

```sh
dotnet publish src/Rhythmia --configuration Release --runtime linux-x64 --self-contained false --output /tmp/rhythmia-publish
dotnet /tmp/rhythmia-publish/Rhythmia.dll
```

Os testes usam respostas HTTP simuladas e bancos temporários; não precisam de
token ou conexão ao Discord. Cobrem seleção com/sem menção, cadastro e atualização,
persistência entre instâncias, respostas inválidas/indisponíveis, erros de rede,
timeout, cache, cotas e preparação/renderização do gráfico.

### Persistência em produção

**SQLite precisa de armazenamento persistente em produção.** Monte um volume
durável e aponte `SQLITE_PATH` para esse volume. O usuário do processo precisa de
permissão de escrita no diretório. Não use o sistema de arquivos efêmero de um
contêiner para os cadastros. Faça backups consistentes do banco e execute uma
instância do bot por banco. O cache HTTP é apenas em memória e se perde ao reiniciar.

Capas dos mapas e fotos dos jogadores ficam nas pastas `covers` e `avatars`, ao lado
do banco. Podem ser apagadas e não precisam de backup: o bot baixa tudo de novo. Ao
iniciar e uma vez por dia, saem as imagens sem uso há mais de `IMAGE_CACHE_DAYS` e,
acima de `IMAGE_CACHE_MAX_MB`, as que estão há mais tempo sem uso. As fotos são
renovadas a cada 24 horas.

## Comandos

- `/cadastrar usuario_osu`: valida o perfil pela API antes de associá-lo à conta
  Discord de quem executa. Uma nova execução atualiza o cadastro. A confirmação
  é privada. Isso é uma associação informada pelo usuário, **não uma prova de
  propriedade da conta osu!**.
- `/perfil [usuario]`: apresenta níveis/habilidades, confiança, tetos demonstrados,
  características e data da análise em cartão PNG.
- `/skills [usuario]`: combina `/skills` e `/overview` em um PNG horizontal,
  escuro com detalhes rosa, cabeçalho destacado e informações no fundo principal.
  Exibe overall em destaque com um selo Top X% ao lado, radar de escala fixa
  0–100 com nomes ao redor (ou em colunas para mais de 12 eixos),
  barras das cinco maiores skills, cores por skillset com tons para cada
  skill e até três cards compactos lado a lado de jogadas das últimas 24 horas
  (incluindo falhas), com título, artista, dificuldade, grade ou falha, SR,
  precisão, PP, combo, misses e mods em cards mais altos.
  Cada card usa a capa do beatmap como fundo quando disponível.
  A API pode não retornar jogadas nesse período; falhas da consulta
  são indicadas no cartão. Abaixo do radar ficam Star Rating confortável
  (`sr_comfort`), Peak Star Rating (`sr_peak`) e faixa de AR, seguidos pelos
  skillsets alinhados em uma única linha horizontal.
- `/overview [usuario]`: mostra avatar, país, rankings, PP, precisão, quantidade
  de jogadas e resumo retornado pela API em cartão PNG.
- `/recomendar [usuario] [foco] [estrelas_max] [mods] [treinar]`: cartão PNG com até
  cinco beatmaps sugeridos pela API, com capa, dificuldade, duração, BPM, mod ou velocidade,
  mapper e estimativas de precisão, FC e PP, mais um botão para abrir cada mapa.
  Mapas sem ranking ou Loved aparecem sem PP, e um mapset nunca se repete. `foco` é
  evoluir (padrão), farmar PP ou conforto; `mods` limita a NM, HR, DT ou EZ (a API
  não devolve HD nem FL); `treinar` põe primeiro os mapas que treinam a habilidade.
  Cada pessoa pode usar o comando uma vez a cada 30 segundos.
- `/evolucao [usuario]`: cartão PNG com a linha do tempo do overall e de cada
  habilidade (teto comprovado por jogadas, escala 0–100). Exige ao menos duas
  jogadas em momentos diferentes que tenham elevado alguma habilidade.
- `/comparar usuario [outro]`: cartão PNG com radar sobreposto e valores por
  habilidade de dois jogadores cadastrados. Sem `outro`, compara quem executa com
  `usuario`. O radar usa apenas habilidades avaliadas para os dois.

Em `/perfil`, `/skills`, `/overview`, `/recomendar` e `/evolucao`, `usuario` é uma menção do Discord. Sem menção, usa-se o
cadastro de quem executa; com menção, somente o cadastro da pessoa mencionada,
sem fallback silencioso. Campos ausentes aparecem como indisponíveis. As
consultas são adiadas enquanto a API e o renderizador trabalham.

## API e limites conhecidos

Base: `https://osu-api.animefootballtcg.store`

Documentação: `https://osu-api.animefootballtcg.store/docs`

O esquema público e uma resposta real de `/skills` foram consultados para confirmar
os campos de ratings e preferências. `ability`, `demonstrated`, `confidence`,
`traits`, `strongest` e `summary` preservam o JSON recebido sem pressupor sua
estrutura interna.
Os cartões apresentam os fatos disponíveis sem presumir subcampos; textos longos
podem ser abreviados.
Um resumo dos top plays só pode mostrar o que a API realmente fornecer em `summary`.

Endpoints utilizados:

- `GET /api/v1/players/{username}`
- `GET /api/v1/players/{username}/skills`
- `GET /api/v1/players/{username}/overview`
- `GET /api/v1/players/{username}/recent-plays` (últimas 24 horas, incluindo falhas)
- `GET /api/v1/players/{username}/recommendations`
- `GET /api/v1/players/{username}/skill-history`
- `GET /api/v1/limits` (consulta de cotas e custos na inicialização; falhas não impedem o bot de conectar)

Nomes são codificados como um único segmento da URL. A chave é opcional para
consulta. Não há tentativas automáticas de repetir consultas que consomem cota.
Consultas a caminhos diferentes rodam em paralelo (até 6 simultâneas); chamadas
simultâneas ao mesmo caminho compartilham uma única requisição. Há timeout de 90
segundos por requisição e cache com expiração e tamanho
limitado. São respeitados `X-RateLimit-Limit`, `X-RateLimit-Remaining` e
`X-RateLimit-Reset`; o reset aceita segundos restantes (formato atual da API),
timestamp Unix em segundos ou data HTTP.
Evolução e recomendações ficam em cache por 30 minutos; o resto segue `CACHE_TTL_SECONDS`.
Duração e BPM são guardados no SQLite por mapa e mod durante 90 dias e servem para
todos os jogadores: com os mapas já conhecidos, `/recomendar` custa 5 unidades em vez de 15.
Quando a cota chega a zero, novas consultas aguardam o reset. Enquanto isso, o bot usa o
último resultado conhecido, de até 24 horas, e avisa a idade dos dados. Sem reset válido, utiliza-se uma pausa conservadora de
60 segundos. Respostas 429 respeitam `Retry-After` em segundos ou data HTTP,
informando o tempo ao usuário, sem dormir nem repetir automaticamente a interação.

**Top X% é relativo à população analisada pela API**, não necessariamente a
todos os jogadores de osu!. Valores ausentes não viram zero. Ratings sem eixo
ou sem valor válido na escala 0–100 não são usados no gráfico; com menos de três
eixos válidos, o card informa que não há dados suficientes para um radar.
Respostas com mais de 256 ratings são rejeitadas antes da renderização para
evitar consumo excessivo de recursos; os dados nunca são truncados silenciosamente.
Avatares ausentes, inválidos ou indisponíveis são substituídos; downloads locais
são restritos ao host oficial `a.ppy.sh`, sem chave da API e sem redirecionamentos.

Erros de rede, timeout, usuário não encontrado/análise indisponível, resposta
inválida e cota esgotada geram mensagens em português, nunca sucesso fictício.
Logs não apresentam corpos de erro, tokens ou chaves.

## Organização

```text
src/Rhythmia/
  Api/            Contratos, cliente HTTP, cache e controle de cotas
  Persistence/    Cadastros e dados de mapas no SQLite; imagens em disco
  Profiles/       Cadastro validado e seleção de perfil
  Commands/       Comandos, apresentação e download seguro de avatar
  Cards/          Preparação dos ratings e renderização SkiaSharp
  Configuration/  Leitura e validação das variáveis de ambiente
tests/Rhythmia.Tests/
```