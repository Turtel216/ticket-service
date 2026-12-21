using Microsoft.Extensions.DependencyInjection;
using Ticketing.Application.Auth.Login;
using Ticketing.Application.Auth.Register;
using Ticketing.Application.Auth.SeedAdmin;
using Ticketing.Application.Events.CreateEvent;
using Ticketing.Application.Events.GetEventDetails;
using Ticketing.Application.Events.GetSeatMap;
using Ticketing.Application.Events.ListEvents;
using Ticketing.Application.Holds.CreateHold;
using Ticketing.Application.Holds.GetHold;
using Ticketing.Application.Holds.ReleaseHold;

namespace Ticketing.Application;

public static class DependencyInjection
{
    /// <summary>Registers the use case handlers, one scoped instance per request.</summary>
    public static IServiceCollection AddApplication(this IServiceCollection services) => services
        .AddScoped<RegisterHandler>()
        .AddScoped<LoginHandler>()
        .AddScoped<SeedAdminHandler>()
        .AddScoped<CreateEventHandler>()
        .AddScoped<GetEventDetailsHandler>()
        .AddScoped<GetSeatMapHandler>()
        .AddScoped<ListEventsHandler>()
        .AddScoped<CreateHoldHandler>()
        .AddScoped<GetHoldHandler>()
        .AddScoped<ReleaseHoldHandler>();
}
