using BuildingBlocks.Contracts;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace Admin;

public sealed class AdminModule : IModule
{
    public string Name => "admin";

    public void Register(IServiceCollection services, IConfiguration configuration)
    {
        services.AddScoped<AdminService>();
    }

    public void MapEndpoints(IEndpointRouteBuilder app) => app.MapAdminEndpoints();

    /// <summary>管理后台只读别人的集合，没有自己的集合与索引。</summary>
    public Task EnsureIndexesAsync(IServiceProvider services, CancellationToken cancellationToken) =>
        Task.CompletedTask;
}
