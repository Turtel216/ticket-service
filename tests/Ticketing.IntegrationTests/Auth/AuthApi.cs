using System.Net.Http.Json;
using System.Text.Json;

namespace Ticketing.IntegrationTests.Auth;

/// <summary>Calls to the auth endpoints, as a client would make them.</summary>
internal static class AuthApi
{
    public const string Password = "correct horse battery";

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    /// <summary>A mailbox no other test uses, so tests share the database without colliding.</summary>
    public static string NewEmail(string name = "ann") => $"{name}-{Guid.NewGuid():N}@example.com";

    public static Task<HttpResponseMessage> RegisterAsync(this HttpClient client, object body) =>
        client.PostAsJsonAsync("/api/v1/auth/register", body, Ct);

    public static Task<HttpResponseMessage> RegisterAsync(this HttpClient client, string email, string password = Password) =>
        client.RegisterAsync(new { email, password });

    public static async Task<JsonElement> JsonAsync(this HttpResponseMessage response) =>
        await response.Content.ReadFromJsonAsync<JsonElement>(Ct);

    public static Task<HttpResponseMessage> LoginAsync(this HttpClient client, object body) =>
        client.PostAsJsonAsync("/api/v1/auth/login", body, Ct);

    public static Task<HttpResponseMessage> LoginAsync(this HttpClient client, string email, string password = Password) =>
        client.LoginAsync(new { email, password });
}
