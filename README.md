# Rhythmia

Bot de Discord em português para perfis e habilidades de **osu!standard**, usando
.NET 10, Discord.Net, SQLite e SkiaSharp. Não exige login individual do osu! e
não utiliza endpoints `/me`.

## Pré-requisitos

- SDK .NET 10 para compilar; runtime .NET 10 para executar uma publicação.
- Aplicação com bot no [Discord Developer Portal](https://discord.com/developers/applications).
- Acesso HTTPS ao Discord, à API e, opcionalmente, a `a.ppy.sh` para avatares.
- No Linux, fontes instaladas (por exemplo, DejaVu Sans / `fonts-dejavu-core`
  no Ubuntu). O projeto inclui `SkiaSharp.NativeAssets.Linux.NoDependencies`
  para renderização nativa sem dependência de fontconfig. Use Linux com glibc;
  Alpine/musl não é o alvo desta configuração.

## Configuração

Use `.env.example` como referência, sem colocar credenciais no arquivo de exemplo.
Configure as variáveis no ambiente do processo ou no gerenciador de segredos da
hospedagem. **O bot não carrega arquivos `.env` automaticamente.**

| Variável | Descrição |
| --- | --- |
| `DISCORD_TOKEN` | Obrigatória: token do bot, fornecido pelo ambiente. |
| `OSU_API_KEY` | Opcional: chave enviada exclusivamente no cabeçalho `X-API-Key` da API. |
| `SQLITE_PATH` | Caminho do banco; padrão `data/rhythmia.db`, relativo ao diretório de execução. |
| `CACHE_TTL_SECONDS` | Expiração do cache em segundos; inteiro positivo, padrão `300`. |
| `DISCORD_GUILD_ID` | Opcional: ID do servidor de desenvolvimento para registro imediato dos comandos. Sem ele, registro global. |

Nunca adicione token ou chave ao código, ao README ou ao controle de versão.
O `.gitignore` exclui arquivos de ambiente e bancos locais. O SQLite guarda
**somente o ID do Discord e o nome cadastrado do osu!**, não credenciais.

### Registro dos comandos

1. Crie o bot no Developer Portal e configure seu token no ambiente.
2. Na instalação OAuth2, selecione os escopos `bot` e `applications.commands`.
3. Conceda permissões para visualizar canais, enviar mensagens, inserir links
   (embeds) e anexar arquivos; não é necessário conceder Administrador.
4. Convide o bot ao servidor e execute-o. Ele registra os quatro comandos ao
   conectar. Comandos globais podem demorar para aparecer; use
   `DISCORD_GUILD_ID` durante desenvolvimento. Ao trocar entre registros de
   servidor e globais, remova comandos antigos no Discord se aparecerem duplicados.

Não são necessários intents privilegiados nem acesso ao conteúdo das mensagens.

## Executar e testar

Na raiz do repositório, com as variáveis configuradas:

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

## Comandos

- `/cadastrar usuario_osu`: valida o perfil pela API antes de associá-lo à conta
  Discord de quem executa. Uma nova execução atualiza o cadastro. A confirmação
  é privada. Isso é uma associação informada pelo usuário, **não uma prova de
  propriedade da conta osu!**.
- `/perfil [usuario]`: apresenta níveis/habilidades, confiança, tetos demonstrados,
  características e data da análise.
- `/skills [usuario]`: combina `/skills` e `/overview` em um PNG horizontal,
  escuro com detalhes rosa e identidade própria Rhythmia. Radar de escala fixa
  0–100, barras das cinco maiores skills, cores por família e preferências.
- `/overview [usuario]`: mostra avatar, país, rankings, PP, precisão, quantidade
  de jogadas e resumo retornado pela API.

Nas três consultas, `usuario` é uma menção do Discord. Sem menção, usa-se o
cadastro de quem executa; com menção, somente o cadastro da pessoa mencionada,
sem fallback silencioso. Campos ausentes aparecem como indisponíveis. As
consultas são adiadas enquanto a API e o renderizador trabalham.

## API e limites conhecidos

Base: `https://osu-api.animefootballtcg.store`

Documentação: `https://osu-api.animefootballtcg.store/docs`

**Limitação:** a documentação estava inacessível por falha de resolução DNS no
ambiente de implementação. Esta versão segue exclusivamente os contratos
resumidos do enunciado; não foi possível confirmar respostas reais ou custos
atuais. `ability`, `demonstrated`, `confidence`, `traits`, `strongest` e `summary`
preservam o JSON recebido, pois suas estruturas internas não foram especificadas.
Os embeds apresentam os fatos disponíveis sem presumir subcampos; um resumo dos
top plays só pode mostrar o que a API realmente fornecer em `summary`.

Endpoints utilizados:

- `GET /api/v1/players/{username}`
- `GET /api/v1/players/{username}/skills`
- `GET /api/v1/players/{username}/overview`
- `GET /api/v1/limits` (consulta de cotas e custos na inicialização; falhas não impedem o bot de conectar)

Nomes são codificados como um único segmento da URL. A chave é opcional para
consulta. Não há tentativas automáticas de repetir consultas que consomem cota.
As requisições são serializadas, têm timeout e cache com expiração e tamanho
limitado. São respeitados `X-RateLimit-Limit`, `X-RateLimit-Remaining` e
`X-RateLimit-Reset`; o reset aceita timestamp Unix em segundos ou data HTTP.
Quando a cota chega a zero, novas consultas aguardam o reset (dados ainda em cache
podem ser utilizados). Sem reset válido, utiliza-se uma pausa conservadora de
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
  Persistence/    Associação Discord → nome osu! no SQLite
  Profiles/       Cadastro validado e seleção de perfil
  Commands/       Comandos, apresentação e download seguro de avatar
  Cards/          Preparação dos ratings e renderização SkiaSharp
  Configuration/  Leitura e validação das variáveis de ambiente
tests/Rhythmia.Tests/
```