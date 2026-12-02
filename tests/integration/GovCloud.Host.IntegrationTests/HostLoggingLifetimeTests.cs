using GovCloud.Host.IntegrationTests.Authentication;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Hosting;

namespace GovCloud.Host.IntegrationTests;

public sealed class HostLoggingLifetimeTests
{
    [Fact]
    public async Task Disposing_other_hosts_keeps_surviving_host_logging_available()
    {
        using var survivor = new AuthenticationApiFactory();
        using var client = survivor.CreateClient();
        Assert.IsType<CoordinatedTestHost>(survivor.Services.GetRequiredService<IHost>());
        await Task.WhenAll(Enumerable.Range(0, 8).Select(async _ =>
        {
            await using var other = new AuthenticationApiFactory();
            using var otherClient = other.CreateClient();
            using var response = await otherClient.GetAsync("/health/live");
            response.EnsureSuccessStatusCode();
        }));
        survivor.Services.GetRequiredService<ILogger<HostLoggingLifetimeTests>>().LogWarning("Surviving host lifetime probe");
        using var final = await client.GetAsync("/health/live");
        final.EnsureSuccessStatusCode();
    }
}
