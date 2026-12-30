using System.Reflection;
using System.Runtime.CompilerServices;
using Discord;
using Discord.Interactions;
using Discord.WebSocket;
using Rhythmia.Api;
using Rhythmia.Cards;
using Rhythmia.Commands;
using Rhythmia.Configuration;
using Rhythmia.Persistence;
using Rhythmia.Profiles;

namespace Rhythmia;

public static class Program
{
    private static readonly TimeSpan RecommendationInterval = TimeSpan.FromSeconds(30);
    private static readonly ConditionalWeakTable<IDiscordInteraction, ErrorState> ErrorResponses = new();

    public static async Task<int> Main()
    {
        BotSettings settings;
        try { settings = BotSettings.FromAppSettings(AppContext.BaseDirectory); }
        catch (InvalidOperationException exception)
        {
            Console.Error.WriteLine(exception.Message);
            return 1;
        }

        using var cancellation = new CancellationTokenSource();
        ConsoleCancelEventHandler cancel = (_, args) => { args.Cancel = true; cancellation.Cancel(); };
        Console.CancelKeyPress += cancel;
        try
        {
            using var http = new HttpClient(new HttpClientHandler { AllowAutoRedirect = false })
                { Timeout = OsuApiClient.RequestTimeout + TimeSpan.FromSeconds(10) };
            // Next to the database, so that a single volume keeps everything.
            var images = new ImageCache(Path.GetDirectoryName(Path.GetFullPath(settings.SqlitePath))!,
                settings.ImageCacheMaxUnused, settings.ImageCacheMaxBytes);
            using var avatars = new AvatarDownloader(cache: images);
            using var client = new DiscordSocketClient(new DiscordSocketConfig
            {
                GatewayIntents = GatewayIntents.Guilds,
                LogLevel = LogSeverity.Warning,
                DefaultRetryMode = RetryMode.AlwaysRetry
            });
            using var interactions = new InteractionService(client.Rest, new InteractionServiceConfig
            {
                DefaultRunMode = RunMode.Async,
                LogLevel = LogSeverity.Warning
            });
            var store = new ProfileStore(settings.SqlitePath);
            await store.InitializeAsync();
            var mapDetails = new MapDetailStore(settings.SqlitePath);
            await mapDetails.InitializeAsync();
            using var apiClient = new OsuApiClient(http, settings.OsuApiKey, settings.CacheTtl);
            IOsuApi api = apiClient;
            var services = new BotServices(client, interactions, api, store,
                new ProfileService(store, api), new SkillCardRenderer(), avatars,
                mapDetails, new UserCooldown(RecommendationInterval));
            client.Log += SafeLogAsync;
            interactions.Log += SafeLogAsync;
            await interactions.AddModulesAsync(Assembly.GetExecutingAssembly(), services);
            var registrationStarted = 0;
            var limitsTask = Task.CompletedTask;
            var cleanTask = Task.Run(() => CleanImagesAsync(images, cancellation.Token));
            client.Ready += async () =>
            {
                if (Interlocked.Exchange(ref registrationStarted, 1) != 0) return;
                try
                {
                    if (settings.DiscordGuildId is { } guild)
                        await interactions.RegisterCommandsToGuildAsync(guild);
                    else
                        await interactions.RegisterCommandsGloballyAsync();
                    Console.WriteLine("Rhythmia conectado; comandos registrados.");
                    limitsTask = Task.Run(() => ProbeLimitsAsync(api, cancellation.Token));
                }
                catch (Exception exception)
                {
                    Console.Error.WriteLine($"Falha ao registrar comandos: {exception.GetType().Name}");
                }
            };
            client.InteractionCreated += async interaction =>
            {
                try
                {
                    var result = await interactions.ExecuteCommandAsync(new SocketInteractionContext(client, interaction), services);
                    if (!result.IsSuccess)
                        await ReplyErrorAsync(interaction);
                }
                catch (Exception exception)
                {
                    Console.Error.WriteLine($"Falha na interação: {exception.GetType().Name}");
                    await ReplyErrorAsync(interaction);
                }
            };
            interactions.SlashCommandExecuted += async (_, context, result) =>
            {
                if (!result.IsSuccess)
                {
                    Console.Error.WriteLine($"Falha na execução: {result.Error}");
                    await ReplyErrorAsync(context.Interaction);
                }
            };
            try
            {
                await client.LoginAsync(TokenType.Bot, settings.DiscordToken);
                await client.StartAsync();
                try { await Task.Delay(Timeout.InfiniteTimeSpan, cancellation.Token); }
                catch (OperationCanceledException) when (cancellation.IsCancellationRequested) { }
            }
            finally
            {
                cancellation.Cancel();
                await limitsTask;
                await cleanTask;
                await client.StopAsync();
                await client.LogoutAsync();
            }
            return 0;
        }
        catch (Exception exception)
        {
            Console.Error.WriteLine($"Não foi possível iniciar o Rhythmia: {exception.GetType().Name}");
            return 1;
        }
        finally { Console.CancelKeyPress -= cancel; }
    }

    private static Task SafeLogAsync(LogMessage log)
    {
        if (log.Severity <= LogSeverity.Warning)
            Console.Error.WriteLine($"Discord: {log.Severity}; {log.Exception?.GetType().Name ?? "evento"}");
        return Task.CompletedTask;
    }

    private static async Task ReplyErrorAsync(IDiscordInteraction interaction)
    {
        if (Interlocked.Exchange(ref ErrorResponses.GetValue(interaction, _ => new ErrorState()).Sent, 1) != 0)
            return;
        const string message = "Não foi possível executar o comando. Verifique as opções e tente novamente.";
        try
        {
            if (interaction.HasResponded)
                await interaction.FollowupAsync(message, ephemeral: true, allowedMentions: AllowedMentions.None);
            else
                await interaction.RespondAsync(message, ephemeral: true, allowedMentions: AllowedMentions.None);
        }
        catch (Exception exception)
        {
            Console.Error.WriteLine($"Falha ao responder à interação: {exception.GetType().Name}");
        }
    }

    private static async Task CleanImagesAsync(ImageCache images, CancellationToken cancellationToken)
    {
        using var timer = new PeriodicTimer(TimeSpan.FromDays(1));
        try
        {
            do
            {
                try
                {
                    if (images.Clean() is > 0 and var removed)
                        Console.WriteLine($"Imagens antigas removidas do disco: {removed}.");
                }
                catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
                {
                    Console.Error.WriteLine($"Limpeza de imagens falhou: {exception.GetType().Name}");
                }
            } while (await timer.WaitForNextTickAsync(cancellationToken));
        }
        catch (OperationCanceledException) { }
    }

    private static async Task ProbeLimitsAsync(IOsuApi api, CancellationToken cancellationToken)
    {
        try
        {
            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            timeout.CancelAfter(TimeSpan.FromSeconds(5));
            await api.GetLimitsAsync(timeout.Token);
        }
        catch (Exception exception)
        {
            Console.Error.WriteLine($"Limites da API indisponíveis: {exception.GetType().Name}");
        }
    }

    private sealed class ErrorState
    {
        public int Sent;
    }

}
