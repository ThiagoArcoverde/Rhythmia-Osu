using System.Data.Common;
using Discord;
using Discord.Interactions;
using Rhythmia.Api;
using Rhythmia.Cards;
using Rhythmia.Persistence;
using Rhythmia.Profiles;

namespace Rhythmia.Commands;

public sealed class PlayerInsightCommands(ProfileService profiles, IOsuApi api, AvatarDownloader avatars,
    MapDetailStore mapDetails, UserCooldown cooldown) : OsuModuleBase
{
    private const string UserDescription = "Usuário do Discord com cadastro no Rhythmia.";

    [SlashCommand("recomendar", "Receba sugestões de beatmaps para o jogador cadastrado.", runMode: RunMode.Async)]
    public Task RecommendAsync(
        [Summary("usuario", UserDescription)] IUser? user = null,
        [Summary("foco", "Objetivo das sugestões (padrão: evoluir).")]
        [Choice("Evoluir", "improve"), Choice("Farmar PP", "farm"), Choice("Conforto", "comfort")]
        string focus = "improve",
        [Summary("estrelas_max", "Dificuldade máxima em estrelas.")][MinValue(1)][MaxValue(15)]
        double? maxStars = null,
        [Summary("mods", "Só mapas com este mod (padrão: todos).")]
        [Choice("Sem mod (NM)", "NM"), Choice("Hard Rock (HR)", "HR"), Choice("Double Time (DT)", "DT"), Choice("Easy (EZ)", "EZ")]
        string? mods = null,
        [Summary("treinar", "Habilidade que você quer treinar.")]
        [Choice("Snap Aim", "snap_aim"), Choice("Flow Aim", "flow_aim"), Choice("Wide Angle Aim", "wide_angle_aim"),
         Choice("Precision", "precision"), Choice("Aim Stamina", "aim_stamina"), Choice("Speed", "speed"),
         Choice("Speed Stamina", "speed_stamina"), Choice("Finger Control", "finger_control"),
         Choice("Density Reading", "density_reading"), Choice("Slider Control", "slider_control"),
         Choice("Accuracy", "accuracy")]
        string? training = null)
    {
        if (cooldown.Start(Context.User.Id) is { } wait)
            return RespondAsync($"Aguarde {Math.Ceiling(wait.TotalSeconds):0} s para pedir novas recomendações.",
                ephemeral: true, allowedMentions: AllowedMentions.None);
        return RunAsync(async () =>
        {
            string username;
            try { username = await profiles.SelectAsync(Context.User.Id, user?.Id); }
            catch (ProfileSelectionException)
            {
                // Nothing was spent, and the person may register and try again right away.
                cooldown.Reset(Context.User.Id);
                throw;
            }
            var recommendations = await api.GetRecommendationsAsync(username, focus, maxStars, mods, training);
            var items = RecommendationCardRenderer.Select(recommendations, training);
            if (items.Count == 0)
            {
                await FollowupAsync("Nenhum beatmap recomendado com esses critérios. Tente outros filtros.",
                    allowedMentions: AllowedMentions.None);
                return;
            }
            var avatar = avatars.DownloadAvatarAsync(recommendations.UserId);
            var details = LoadDetailsAsync(api, username, items, mapDetails);
            var covers = new Dictionary<long, byte[]>();
            var downloads = items.Where(item => item.SetId is > 0)
                .Select(async item => (Id: item.SetId!.Value, Image: await avatars.DownloadBeatmapCoverAsync(item.SetId)));
            foreach (var (id, cover) in await Task.WhenAll(downloads))
            {
                if (cover is not null) covers[id] = cover;
            }
            var png = RecommendationCardRenderer.Render(username,
                RecommendationText.Criteria(focus, maxStars, mods, training), items, await avatar, covers, await details);
            using var image = new MemoryStream(png, writable: false);
            // Outside an embed Discord shows the card much larger.
            await FollowupWithFileAsync(image, "recomendacoes.png",
                text: DiscordText.StaleNotice(recommendations) is { Length: > 0 } notice ? notice.Trim() : null,
                components: RecommendationText.Buttons(items), allowedMentions: AllowedMentions.None);
        });
    }

    [SlashCommand("evolucao", "Veja como as habilidades do jogador mudaram com o tempo.", runMode: RunMode.Async)]
    public Task EvolutionAsync([Summary("usuario", UserDescription)] IUser? user = null) =>
        RunAsync(async () =>
        {
            var username = await profiles.SelectAsync(Context.User.Id, user?.Id);
            var history = await api.GetSkillHistoryAsync(username);
            var chart = new EvolutionChartData(history);
            var safeName = DiscordText.Safe(username, 200);
            if (!chart.HasEnoughHistory)
            {
                await FollowupAsync($"Ainda não há histórico suficiente para mostrar a evolução de **{safeName}**. " +
                    "São necessárias ao menos duas jogadas, em momentos diferentes, que tenham elevado alguma habilidade.",
                    allowedMentions: AllowedMentions.None);
                return;
            }
            var avatar = await avatars.DownloadAvatarAsync(history.UserId);
            using var image = new MemoryStream(EvolutionCardRenderer.Render(username, chart, avatar), writable: false);
            await FollowupWithFileAsync(image, "evolucao.png", text: $"Evolução de **{safeName}**." + DiscordText.StaleNotice(history),
                allowedMentions: AllowedMentions.None);
        });

    [SlashCommand("comparar", "Compare as habilidades de dois jogadores cadastrados.", runMode: RunMode.Async)]
    public Task CompareAsync(
        [Summary("usuario", UserDescription)] IUser user,
        [Summary("outro", "Segundo jogador; sem ele, a comparação é com você.")] IUser? other = null) =>
        RunAsync(async () =>
        {
            var (firstId, secondId) = ComparisonPair(Context.User.Id, user.Id, other?.Id);
            var first = await profiles.SelectAsync(Context.User.Id, firstId);
            var second = await profiles.SelectAsync(Context.User.Id, secondId);
            if (first.Equals(second, StringComparison.OrdinalIgnoreCase))
                throw new ProfileSelectionException("Escolha dois jogadores com perfis do osu! diferentes.");
            var firstSkills = api.GetSkillsAsync(first);
            var secondSkills = api.GetSkillsAsync(second);
            await Task.WhenAll(firstSkills, secondSkills);
            var firstAvatar = avatars.DownloadAvatarAsync((await firstSkills).UserId);
            var secondAvatar = avatars.DownloadAvatarAsync((await secondSkills).UserId);
            var png = ComparisonCardRenderer.Render(first, await firstSkills, second, await secondSkills,
                await firstAvatar, await secondAvatar);
            using var image = new MemoryStream(png, writable: false);
            await FollowupWithFileAsync(image, "comparacao.png",
                text: $"**{DiscordText.Safe(first, 200)}** × **{DiscordText.Safe(second, 200)}**" +
                    DiscordText.StaleNotice(await firstSkills, await secondSkills),
                allowedMentions: AllowedMentions.None);
        });

    // Length and BPM are extras: a failed or slow lookup must not hold the card back.
    public static async Task<IReadOnlyDictionary<long, MapDetail>> LoadDetailsAsync(IOsuApi api, string username,
        IReadOnlyList<Recommendation> items, MapDetailStore? store = null, TimeSpan? limit = null)
    {
        using var timeout = new CancellationTokenSource(limit ?? TimeSpan.FromSeconds(10));
        var details = await Task.WhenAll(items.Select(async item =>
        {
            var id = item.BeatmapId!.Value;
            try
            {
                if (store is not null && await TryStoreAsync(() => store.GetAsync(id, item.Variant, timeout.Token)) is { } saved)
                    return saved;
                var detail = await api.GetMapDetailAsync(username, id, item.Variant, timeout.Token);
                if (store is not null)
                    await TryStoreAsync(async () =>
                    {
                        await store.SaveAsync(id, item.Variant, detail);
                        return detail;
                    });
                return detail;
            }
            catch (Exception exception) when (exception is ApiException or OperationCanceledException)
            {
                Console.Error.WriteLine($"Detalhes do mapa indisponíveis: {exception.GetType().Name}");
                return null;
            }
        }));
        return items.Zip(details).Where(pair => pair.Second is not null)
            .ToDictionary(pair => pair.First.BeatmapId!.Value, pair => pair.Second!);
    }

    private static async Task<MapDetail?> TryStoreAsync(Func<Task<MapDetail?>> access)
    {
        try { return await access(); }
        catch (DbException exception)
        {
            Console.Error.WriteLine($"Banco de mapas indisponível: {exception.GetType().Name}");
            return null;
        }
    }

    public static (ulong First, ulong Second) ComparisonPair(ulong callerId, ulong userId, ulong? otherId)
    {
        var pair = otherId is { } other ? (userId, other) : (callerId, userId);
        return pair.Item1 != pair.Item2 ? pair
            : throw new ProfileSelectionException("Escolha um jogador diferente para comparar.");
    }
}
