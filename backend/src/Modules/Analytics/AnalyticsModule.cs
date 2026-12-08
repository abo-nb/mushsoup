using BuildingBlocks.Contracts;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace Analytics;

public sealed class AnalyticsModule : IModule
{
    public string Name => "analytics";

    public void Register(IServiceCollection services, IConfiguration configuration)
    {
        var section = configuration.GetSection(AnalyticsOptions.SectionName);
        var options = new AnalyticsOptions
        {
            FlushSeconds = section.GetValue("FlushSeconds", 30),
            RetentionDays = section.GetValue("RetentionDays", 180),
        };

        services.AddSingleton(options);
        services.AddSingleton<AnalyticsBuffer>();
        services.AddScoped<AnalyticsService>();
        services.AddHostedService<AnalyticsFlushService>();
    }

    public void MapEndpoints(IEndpointRouteBuilder app) => app.MapAnalyticsEndpoints();

    public async Task EnsureIndexesAsync(IServiceProvider services, CancellationToken cancellationToken)
    {
        using var scope = services.CreateScope();
        await scope.ServiceProvider.GetRequiredService<AnalyticsService>().EnsureIndexesAsync(cancellationToken);
    }
}
