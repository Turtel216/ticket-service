using System.Net.Http.Headers;
using System.Net.Http.Json;

namespace Ticketing.IntegrationTests.Events;

/// <summary>Calls to the event endpoints, as a client would make them.</summary>
internal static class EventsApi
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public static async Task<HttpResponseMessage> CreateEventAsync(this HttpClient client, object body, string? token)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, new Uri("api/v1/events", UriKind.Relative))
        {
            Content = JsonContent.Create(body),
        };

        request.Headers.Authorization = token is null ? null : new AuthenticationHeaderValue("Bearer", token);
        return await client.SendAsync(request, Ct);
    }

    public static object NewEvent(DateTimeOffset now, params object[] sections) =>
        new { name = $"Concert {Guid.NewGuid():N}", venue = "Arena", startsAt = now.AddDays(30), sections };

    public static object Section(string name, params object[] rows) => new { name, rows };

    public static object Row(string name, int seatCount, long amount = 4500, string currency = "EUR") =>
        new { name, seatCount, price = new { amount, currency } };

    public static Task<HttpResponseMessage> GetSeatMapAsync(this HttpClient client, Guid eventId) =>
        client.GetAsync(new Uri($"/api/v1/events/{eventId}/seats", UriKind.Relative), Ct);

    public static Task<HttpResponseMessage> ListEventsAsync(this HttpClient client, string? cursor = null, int? limit = null)
    {
        var query = string.Join('&', new[]
        {
            cursor is null ? null : $"cursor={Uri.EscapeDataString(cursor)}",
            limit is null ? null : $"limit={limit}",
        }.OfType<string>());
        return client.GetAsync(new Uri($"/api/v1/events?{query}", UriKind.Relative), Ct);
    }
    public static Task<HttpResponseMessage> GetEventAsync(this HttpClient client, Guid eventId) =>
        client.GetAsync(new Uri($"/api/v1/events/{eventId}", UriKind.Relative), Ct);
}
