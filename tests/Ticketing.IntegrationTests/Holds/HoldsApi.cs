using System.Net.Http.Json;
using System.Text;
using Ticketing.IntegrationTests.Auth;

namespace Ticketing.IntegrationTests.Holds;

/// <summary>Calls to the hold endpoints, as a client would make them.</summary>
internal static class HoldsApi
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public static Task<HttpResponseMessage> CreateHoldAsync(this HttpClient client, Guid eventId, params IEnumerable<Guid> seatIds) =>
        client.PostAsJsonAsync($"/api/v1/events/{eventId}/holds", new { seatIds }, Ct);

    /// <summary>Sends <paramref name="json"/> as it is, for bodies a typed client could not write.</summary>
    public static Task<HttpResponseMessage> CreateHoldAsync(this HttpClient client, Guid eventId, string json) =>
        client.PostAsync(
            new Uri($"/api/v1/events/{eventId}/holds", UriKind.Relative),
            new StringContent(json, Encoding.UTF8, "application/json"),
            Ct);

    public static Task<HttpResponseMessage> GetHoldAsync(this HttpClient client, Guid holdId) =>
    client.GetAsync(new Uri($"/api/v1/holds/{holdId}", UriKind.Relative), Ct);

    public static Task<HttpResponseMessage> ReleaseHoldAsync(this HttpClient client, Guid holdId) =>
    client.DeleteAsync(new Uri($"/api/v1/holds/{holdId}", UriKind.Relative), Ct);


    /// <summary>Holds the seats through the API and returns the new hold's ID.</summary>
    public static async Task<Guid> HoldSeatsAsync(this HttpClient client, Guid eventId, params IEnumerable<Guid> seatIds)
    {
        var response = await client.CreateHoldAsync(eventId, seatIds);
        response.EnsureSuccessStatusCode();
        return (await response.JsonAsync()).GetProperty("holdId").GetGuid();
    }

}
