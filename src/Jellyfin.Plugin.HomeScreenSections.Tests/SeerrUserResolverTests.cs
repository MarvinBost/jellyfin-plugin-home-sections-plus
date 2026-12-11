using Jellyfin.Database.Implementations.Entities;
using Jellyfin.Plugin.HomeScreenSections.Helpers;
using Newtonsoft.Json.Linq;
using Xunit;

namespace Jellyfin.Plugin.HomeScreenSections.Tests;

public class SeerrUserResolverTests
{
    private static User JellyfinUser(string username) => new User(username, "Default", "Default");

    private static JObject SeerrUser(int id, string? jellyfinUserId, string? jellyfinUsername)
        => new JObject { ["id"] = id, ["jellyfinUserId"] = jellyfinUserId, ["jellyfinUsername"] = jellyfinUsername };

    [Fact]
    public void Matches_the_jellyfin_user_id_even_after_a_rename()
    {
        User user = JellyfinUser("Marvin");

        int? id = SeerrUserResolver.Match(new[]
        {
            SeerrUser(3, Guid.NewGuid().ToString("N"), "Marvin"),
            SeerrUser(7, user.Id.ToString("N"), "old-name")
        }, user);

        Assert.Equal(7, id);
    }

    [Fact]
    public void Accepts_the_id_with_dashes()
    {
        User user = JellyfinUser("Marvin");

        Assert.Equal(5, SeerrUserResolver.Match(new[] { SeerrUser(5, user.Id.ToString("D"), null) }, user));
    }

    [Fact]
    public void Falls_back_to_the_username_regardless_of_case()
    {
        User user = JellyfinUser("Marvin");

        Assert.Equal(4, SeerrUserResolver.Match(new[] { SeerrUser(4, null, "marvin") }, user));
    }

    [Fact]
    public void Returns_null_without_a_matching_account()
    {
        User user = JellyfinUser("Marvin");

        Assert.Null(SeerrUserResolver.Match(new[] { SeerrUser(2, Guid.NewGuid().ToString("N"), "someone") }, user));
        Assert.Null(SeerrUserResolver.Match(Array.Empty<JObject>(), user));
    }

    [Theory]
    [InlineData("https://host.example/user/seerr", "https://host.example/user/seerr/api/v1/user")]
    [InlineData("https://host.example/user/seerr/", "https://host.example/user/seerr/api/v1/user")]
    [InlineData("http://localhost:5055", "http://localhost:5055/api/v1/user")]
    public void Keeps_the_sub_path_of_the_Seerr_address(string configured, string expected)
    {
        Assert.Equal(expected, new Uri(SeerrUserResolver.CreateBaseUri(configured), "api/v1/user").ToString());
    }
}
