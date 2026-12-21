using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Santechture.Shared.Modules;

namespace Santechture.Modules.Procurement;

public sealed class ProcurementModule : IModule
{
    public void Add(IServiceCollection services, IConfiguration configuration)
    {
    }

    public void Map(IEndpointRouteBuilder endpoints)
    {
    }
}
