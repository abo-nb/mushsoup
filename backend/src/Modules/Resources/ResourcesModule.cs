using BuildingBlocks.Contracts;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Resources.Contracts;
using Resources.Storage;

namespace Resources;

public sealed class ResourcesModule : IModule
{
    public string Name => "resources";

    public void Register(IServiceCollection services, IConfiguration configuration)
    {
        var section = configuration.GetSection(ResourcesOptions.SectionName);
        var drive = section.GetSection("Drive");

        var options = new ResourcesOptions
        {
            Storage = section["Storage"] ?? "local",
            MaxFileBytes = section.GetValue<long?>("MaxFileBytes") ?? 50 * 1024 * 1024,
            LocalDirectory = section["LocalDirectory"] ?? "data/resources",
            Drive = new DriveResourceOptions
            {
                FolderId = drive["FolderId"] ?? "",
                CredentialsJson = drive["CredentialsJson"] ?? "",
                CredentialsFile = drive["CredentialsFile"] ?? "",
            },
        };

        services.AddSingleton(options);
        services.AddSingleton<ResourceCache>();
        services.AddScoped<ResourceService>();
        services.AddScoped<IResourceDirectory>(sp => sp.GetRequiredService<ResourceService>());

        if (string.Equals(options.Storage.Trim(), "drive", StringComparison.OrdinalIgnoreCase))
        {
            services.AddSingleton<IResourceStorage, DriveResourceStorage>();
        }
        else
        {
            services.AddSingleton<IResourceStorage, LocalResourceStorage>();
        }
    }

    public void MapEndpoints(IEndpointRouteBuilder app) => app.MapResourceEndpoints();

    public async Task EnsureIndexesAsync(IServiceProvider services, CancellationToken cancellationToken)
    {
        // 主动解析存储单例，让 Drive 未配置凭据的 warning 在启动阶段就出现。
        services.GetRequiredService<IResourceStorage>();

        using var scope = services.CreateScope();
        await scope.ServiceProvider
            .GetRequiredService<ResourceService>()
            .EnsureIndexesAsync(cancellationToken);
    }
}
