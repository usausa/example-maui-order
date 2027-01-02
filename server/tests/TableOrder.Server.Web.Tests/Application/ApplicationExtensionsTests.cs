namespace TableOrder.Server.Web.Application;

using System.Net;

using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Server.Kestrel.Core;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

using TableOrder.Server.Web.Settings;

public sealed class ApplicationExtensionsTests
{
    [Fact]
    public async Task ConfigureHttpUsesForwardedHeadersSetting()
    {
        // Arrange
        var builder = WebApplication.CreateSlimBuilder();
        builder.Services.AddSingleton(new ForwardedHeadersSetting { KnownNetworks = ["10.0.0.0/8"], KnownProxies = ["192.168.1.10"], ForwardLimit = 2 });

        // Act
        builder.ConfigureHttp();
        await using var provider = builder.Services.BuildServiceProvider();

        // Assert
        var options = provider.GetRequiredService<IOptions<ForwardedHeadersOptions>>().Value;
        Assert.Contains(IPNetwork.Parse("10.0.0.0/8"), options.KnownIPNetworks);
        Assert.Contains(options.KnownIPNetworks, static x => x.Contains(IPAddress.Loopback));
        Assert.Contains(IPAddress.Parse("192.168.1.10"), options.KnownProxies);
        Assert.Equal(2, options.ForwardLimit);
        Assert.False(provider.GetRequiredService<IOptions<KestrelServerOptions>>().Value.AddServerHeader);
    }
}
