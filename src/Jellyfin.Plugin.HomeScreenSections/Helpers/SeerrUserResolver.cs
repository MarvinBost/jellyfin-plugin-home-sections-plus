using Jellyfin.Database.Implementations.Entities;
using Newtonsoft.Json.Linq;

namespace Jellyfin.Plugin.HomeScreenSections.Helpers;

/// <summary>
/// Finds the Seerr (or Jellyseerr / Overseerr, same API) account of a Jellyfin user. Seerr stores both the Jellyfin user
/// id and username of the accounts imported from Jellyfin: the id is matched first, as it survives renames, then the
/// username without regard to case.
/// </summary>
public static class SeerrUserResolver
{
    /// <param name="client">Client with the Seerr base address and X-Api-Key header set.</param>
    /// <returns>The Seerr user id, or null when the user has no Seerr account.</returns>
    public static int? FindUserId(HttpClient client, User user, CancellationToken cancellationToken = default)
    {
        // The search narrows things down on big servers; listing everyone covers usernames that differ in Seerr.
        return Match(GetUsers(client, $"api/v1/user?take=100&q={Uri.EscapeDataString(user.Username)}", cancellationToken), user)
               ?? Match(GetUsers(client, "api/v1/user?take=1000", cancellationToken), user);
    }

    /// <summary>
    /// Base address for the Seerr client. It always ends with a slash and the API paths are relative ("api/v1/..."),
    /// so a Seerr served under a sub-path (https://host/user/seerr, common on seedboxes) keeps that path.
    /// </summary>
    public static Uri CreateBaseUri(string url)
    {
        string trimmed = url.Trim();
        return new Uri(trimmed.EndsWith('/') ? trimmed : trimmed + "/", UriKind.Absolute);
    }

    public static int? Match(IEnumerable<JObject> seerrUsers, User user)
    {
        JObject[] candidates = seerrUsers.ToArray();
        string jellyfinId = user.Id.ToString("N");

        JObject? match = candidates.FirstOrDefault(x => NormalizeId(x.Value<string>("jellyfinUserId")) == jellyfinId)
                         ?? candidates.FirstOrDefault(x => string.Equals(x.Value<string>("jellyfinUsername"), user.Username, StringComparison.OrdinalIgnoreCase));

        return int.TryParse(match?["id"]?.ToString(), out int id) && id > 0 ? id : null;
    }

    private static string? NormalizeId(string? id)
    {
        return Guid.TryParse(id, out Guid guid) ? guid.ToString("N") : null;
    }

    private static IEnumerable<JObject> GetUsers(HttpClient client, string endpoint, CancellationToken cancellationToken)
    {
        using HttpResponseMessage response = client.GetAsync(endpoint, cancellationToken).GetAwaiter().GetResult();
        if (!response.IsSuccessStatusCode)
        {
            return Array.Empty<JObject>();
        }

        string content = response.Content.ReadAsStringAsync(cancellationToken).GetAwaiter().GetResult();
        try
        {
            return (JToken.Parse(content) as JObject)?["results"] is JArray results
                ? results.OfType<JObject>().ToArray()
                : Array.Empty<JObject>();
        }
        catch (Newtonsoft.Json.JsonException)
        {
            return Array.Empty<JObject>();
        }
    }
}
