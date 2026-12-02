using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Hosting;

namespace GovCloud.Host.IntegrationTests.Authentication;

public sealed class ProductionJwtOptionsBootTests
{
    [Fact]
    public void Empty_authority_in_production_prevents_host_start()
    {
        using var factory = new ProductionEmptyJwtFactory();
        var exception = Assert.ThrowsAny<Exception>(() => factory.CreateClient());
        Assert.Contains("Authority", exception.ToString(), StringComparison.OrdinalIgnoreCase);
    }

    private sealed class ProductionEmptyJwtFactory : WebApplicationFactory<Program>
    {
        protected override void ConfigureWebHost(IWebHostBuilder builder)
        {
            builder.UseEnvironment(Environments.Production);
            builder.ConfigureTestServices(CoordinatedTestHost.Register);
            builder.ConfigureAppConfiguration((_, config) =>
            {
                config.AddInMemoryCollection(new Dictionary<string, string?>(StringComparer.Ordinal)
                {
                    ["ConnectionStrings:Primary"] = "",
                    ["ConnectionStrings:RabbitMq"] = "",
                    ["Authentication:Jwt:Authority"] = "",
                    ["Authentication:Jwt:Audience"] = "",
                    ["Authentication:Jwt:RequireHttpsMetadata"] = "true",
                });
            });
        }
    }
}
