namespace Ticketing.IntegrationTests.Events;

/// <summary>Calls to the event endpoints, as a client would make them.</summary>
internal static class EventsApi
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public static Task<HttpResponseMessage> GetSeatMapAsync(this HttpClient client, Guid eventId) =>
        client.GetAsync(new Uri($"/api/v1/events/{eventId}/seats", UriKind.Relative), Ct);

    public static Task<HttpResponseMessage> GetEventAsync(this HttpClient client, Guid eventId) =>
        client.GetAsync(new Uri($"/api/v1/events/{eventId}", UriKind.Relative), Ct);
}
