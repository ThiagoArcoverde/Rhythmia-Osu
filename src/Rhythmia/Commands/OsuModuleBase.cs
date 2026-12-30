using Discord;
using Discord.Interactions;
using Rhythmia.Api;
using Rhythmia.Profiles;

namespace Rhythmia.Commands;

public abstract class OsuModuleBase : InteractionModuleBase<SocketInteractionContext>
{
    protected async Task RunAsync(Func<Task> action, bool ephemeral = false)
    {
        try
        {
            await DeferAsync(ephemeral);
            await action();
        }
        catch (ProfileSelectionException exception)
        {
            await ErrorAsync(DiscordText.Safe(exception.Message, 500));
        }
        catch (ApiException exception)
        {
            await ErrorAsync(DiscordText.Safe(exception.Message, 1000));
        }
        catch (Exception exception)
        {
            Console.Error.WriteLine($"Falha no comando: {exception.GetType().Name}");
            await ErrorAsync("Não foi possível concluir o comando. Tente novamente mais tarde.");
        }
    }

    private async Task ErrorAsync(string message)
    {
        try
        {
            if (Context.Interaction.HasResponded)
                await FollowupAsync(message, ephemeral: true, allowedMentions: AllowedMentions.None);
            else
                await RespondAsync(message, ephemeral: true, allowedMentions: AllowedMentions.None);
        }
        catch (Exception exception)
        {
            Console.Error.WriteLine($"Falha ao responder: {exception.GetType().Name}");
        }
    }

    protected static EmbedBuilder NewEmbed(string title, string username) =>
        new EmbedBuilder().WithTitle($"{title} — {DiscordText.Safe(username, 200)}")
            .WithColor(new Color(255, 102, 170)).WithFooter("Rhythmia • osu!");
}
