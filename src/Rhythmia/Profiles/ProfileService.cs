using Rhythmia.Api;
using Rhythmia.Persistence;

namespace Rhythmia.Profiles;

public sealed class ProfileSelectionException(string message) : Exception(message);

public sealed class ProfileService(ProfileStore store, IOsuApi api)
{
    public async Task<string> SelectAsync(ulong callerId, ulong? mentionedId = null)
    {
        var selectedId = mentionedId ?? callerId;
        return await store.GetAsync(selectedId) ?? throw new ProfileSelectionException(
            selectedId == callerId
                ? "Você ainda não tem cadastro. Use /cadastrar para associar seu perfil do osu!."
                : "O usuário mencionado ainda não tem cadastro no Rhythmia.");
    }

    public async Task<string> RegisterAsync(ulong discordId, string username, CancellationToken cancellationToken = default)
    {
        username = username.Trim();
        if (username.Length is < 1 or > 100 || username.Any(char.IsControl))
            throw new ProfileSelectionException("Informe um nome de usuário do osu! válido (até 100 caracteres).");
        var profile = await api.GetProfileAsync(username, cancellationToken);
        if (string.IsNullOrWhiteSpace(profile.Username) || profile.Username.Length > 100
            || profile.Username.Any(char.IsControl) || profile.UserId is null or <= 0)
            throw new ApiException("A API retornou um perfil inválido; o cadastro não foi alterado.");
        await store.SaveAsync(discordId, profile.Username);
        return profile.Username;
    }
}
