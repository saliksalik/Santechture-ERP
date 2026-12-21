using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace Santechture.Shared.Modules;

public interface IModule
{
    void Add(IServiceCollection services, IConfiguration configuration);

    void Map(IEndpointRouteBuilder endpoints);
}
