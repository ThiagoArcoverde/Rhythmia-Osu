using Microsoft.Extensions.DependencyInjection;

namespace Rhythmia.Configuration;

public sealed class BotServices(params object[] services) : IServiceProvider, IServiceScopeFactory
{
    public object? GetService(Type serviceType) =>
        serviceType == typeof(IServiceProvider) || serviceType == typeof(IServiceScopeFactory)
            ? this
            : services.FirstOrDefault(serviceType.IsInstanceOfType);

    public IServiceScope CreateScope() => new SingletonScope(this);

    // The application owns the singleton lifetimes; command scopes must not dispose them.
    private sealed class SingletonScope(IServiceProvider provider) : IServiceScope
    {
        public IServiceProvider ServiceProvider => provider;
        public void Dispose() { }
    }
}
