using System.Text.Json.Serialization;
using Serilog;
using Ticketing.Api.Auth;
using Ticketing.Api.Endpoints;
using Ticketing.Api.ErrorHandling;
using Ticketing.Api.RateLimiting;
using Ticketing.Application;
using Ticketing.Infrastructure;
using Ticketing.Infrastructure.Auth;

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddSerilog(static (services, logging) => WriteToSeqWhenConfigured(
        logging.ReadFrom.Configuration(services.GetRequiredService<IConfiguration>()).ReadFrom.Services(services),
        services.GetRequiredService<IConfiguration>()["Seq:ServerUrl"]));

builder.Services.AddProblemDetails(static options => options.CustomizeProblemDetails = ProblemDetailsMapper.Customize);

builder.Services.ConfigureHttpJsonOptions(static options =>
        options.SerializerOptions.Converters.Add(new JsonStringEnumConverter()));

// Request bodies are checked against their DataAnnotations before a handler runs. 400 means validation_failed.
builder.Services.AddValidation();

builder.Services.AddApplication();

builder.Services.AddInfrastructure(builder.Configuration);

builder.Services.AddTicketingAuth();

builder.Services.AddTicketingRateLimits();

if (builder.Environment.IsDevelopment())
{
    builder.Services.AddAdminSeed();
}

var app = builder.Build();

app.UseSerilogRequestLogging(static options => options.EnrichDiagnosticContext = EnrichRequestSummary);

app.UseExceptionHandler();

app.UseStatusCodePages();

app.MapHealthEndpoints();

app.UseAuthentication();
app.UseAuthorization();

app.UseRateLimiter();

var api = app.MapGroup("/api/v1");
api.MapAuthEndpoints();
api.MapEventEndpoints();
api.MapHoldEndpoints();

app.Run();

static LoggerConfiguration WriteToSeqWhenConfigured(LoggerConfiguration logging, string? serverUrl) =>
    string.IsNullOrWhiteSpace(serverUrl) ? logging : logging.WriteTo.Seq(serverUrl);

static void EnrichRequestSummary(IDiagnosticContext diagnostics, HttpContext http)
{
    if (http.GetEndpoint() is RouteEndpoint { RoutePattern.RawText: { } route })
    {
        diagnostics.Set("RouteTemplate", route);
    }

    if (http.User.FindFirst(JwtClaims.Subject)?.Value is { } userId)
    {
        diagnostics.Set("UserId", userId);
    }
}
