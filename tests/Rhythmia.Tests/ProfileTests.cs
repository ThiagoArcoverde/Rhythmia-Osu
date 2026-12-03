using Rhythmia.Api;
using Rhythmia.Persistence;
using Rhythmia.Profiles;

namespace Rhythmia.Tests;

public sealed class ProfileTests : IDisposable
{
    private readonly string directory = Path.Combine(Path.GetTempPath(), "rhythmia-tests-" + Guid.NewGuid());
    private ProfileStore NewStore() => new(Path.Combine(directory, "profiles.db"));

    [Fact]
    public async Task SelectsCallerOrMentionWithoutFallback()
    {
        var store = NewStore();
        await store.InitializeAsync();
        await store.SaveAsync(1, "caller");
        await store.SaveAsync(2, "mention");
        using var http = new HttpClient(new ApiTests.StubHandler(_ => ApiTests.Json("{}")));
        using var api = new OsuApiClient(http);
        var service = new ProfileService(store, api);
        Assert.Equal("caller", await service.SelectAsync(1));
        Assert.Equal("mention", await service.SelectAsync(1, 2));
        Assert.Contains("mencionado", (await Assert.ThrowsAsync<ProfileSelectionException>(() => service.SelectAsync(1, 3))).Message);
        Assert.Contains("/cadastrar", (await Assert.ThrowsAsync<ProfileSelectionException>(() => service.SelectAsync(3))).Message);
    }

    [Fact]
    public async Task RegistrationValidatesUpdatesAndPersistsAcrossInstances()
    {
        var store = NewStore();
        await store.InitializeAsync();
        var handler = new ApiTests.StubHandler(_ => ApiTests.Json("""{"user_id":42,"username":"Canonical 日本"}"""));
        using var http = new HttpClient(handler);
        using var api = new OsuApiClient(http);
        var service = new ProfileService(store, api);
        await store.SaveAsync(ulong.MaxValue, "old");
        Assert.Equal("Canonical 日本", await service.RegisterAsync(ulong.MaxValue, " new name "));
        Assert.Equal(1, handler.Calls);
        var reopened = NewStore();
        await reopened.InitializeAsync();
        Assert.Equal("Canonical 日本", await reopened.GetAsync(ulong.MaxValue));
    }

    [Fact]
    public async Task InvalidApiProfileDoesNotOverwriteRegistration()
    {
        var store = NewStore();
        await store.InitializeAsync();
        await store.SaveAsync(1, "old");
        using var http = new HttpClient(new ApiTests.StubHandler(_ => ApiTests.Json("""{"username":"bad"}""")));
        using var api = new OsuApiClient(http);
        var service = new ProfileService(store, api);
        await Assert.ThrowsAsync<ApiException>(() => service.RegisterAsync(1, "bad"));
        Assert.Equal("old", await store.GetAsync(1));
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("bad\nname")]
    public async Task InvalidInputDoesNotQueryApi(string username)
    {
        var store = NewStore();
        await store.InitializeAsync();
        var handler = new ApiTests.StubHandler(_ => ApiTests.Json("{}"));
        using var http = new HttpClient(handler);
        using var api = new OsuApiClient(http);
        var service = new ProfileService(store, api);
        await Assert.ThrowsAsync<ProfileSelectionException>(() => service.RegisterAsync(1, username));
        Assert.Equal(0, handler.Calls);
    }

    [Fact]
    public async Task StoresNamesAsParametersNotSql()
    {
        var store = NewStore();
        await store.InitializeAsync();
        await store.SaveAsync(1, "x'); DROP TABLE profiles; --");
        await store.SaveAsync(2, "normal");
        Assert.Equal("x'); DROP TABLE profiles; --", await store.GetAsync(1));
        Assert.Equal("normal", await store.GetAsync(2));
    }

    public void Dispose()
    {
        Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools();
        if (Directory.Exists(directory))
            Directory.Delete(directory, true);
    }
}
