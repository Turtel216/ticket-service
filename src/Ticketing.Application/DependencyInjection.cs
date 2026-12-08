using Microsoft.Extensions.DependencyInjection;
using Ticketing.Application.Auth.Login;
using Ticketing.Application.Auth.Register;

namespace Ticketing.Application;

public static class DependencyInjection
{
    /// <summary>Registers the use case handlers, one scoped instance per request.</summary>
    public static IServiceCollection AddApplication(this IServiceCollection services) => services
        .AddScoped<RegisterHandler>()
        .AddScoped<LoginHandler>();
}
