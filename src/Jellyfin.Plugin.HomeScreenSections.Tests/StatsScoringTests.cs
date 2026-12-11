using Jellyfin.Plugin.HomeScreenSections.Services.Stats;
using Xunit;

namespace Jellyfin.Plugin.HomeScreenSections.Tests;

public class StatsScoringTests
{
    private static readonly DateTime Now = new DateTime(2026, 12, 11, 20, 0, 0, DateTimeKind.Utc);

    private static TitleStats Title(double? communityRating = null, params UserActivity[] activities)
    {
        TitleStats title = new TitleStats { ItemId = Guid.NewGuid(), CommunityRating = communityRating };
        foreach (UserActivity activity in activities)
        {
            title.Users[activity.UserId] = activity;
        }

        return title;
    }

    private static UserActivity Watched(double daysAgo, int plays = 1, Guid? user = null)
        => new UserActivity { UserId = user ?? Guid.NewGuid(), LastPlayed = Now.AddDays(-daysAgo), PlayCount = plays, Completed = true };

    [Fact]
    public void Trending_counts_one_viewer_per_user_and_halves_every_week()
    {
        Assert.Equal(1, StatsScoring.Trending(Title(null, Watched(0, plays: 12)), Now), 6);
        Assert.Equal(0.5, StatsScoring.Trending(Title(null, Watched(7)), Now), 6);
        Assert.Equal(1.5, StatsScoring.Trending(Title(null, Watched(0), Watched(7)), Now), 6);
    }

    [Fact]
    public void Trending_ignores_plays_older_than_the_window()
    {
        Assert.Equal(0, StatsScoring.Trending(Title(null, Watched(StatsScoring.TrendingWindowDays + 1)), Now));
    }

    [Fact]
    public void Trending_prefers_several_recent_viewers_over_one_heavy_viewer()
    {
        TitleStats bingedByOne = Title(null, Watched(0, plays: 40));
        TitleStats watchedByThree = Title(null, Watched(3), Watched(4), Watched(5));

        Assert.True(StatsScoring.Trending(watchedByThree, Now) > StatsScoring.Trending(bingedByOne, Now));
    }

    [Fact]
    public void Trending_can_leave_out_the_requesting_user()
    {
        Guid me = Guid.NewGuid();
        TitleStats title = Title(null, Watched(0, user: me), Watched(0));

        Assert.Equal(1, StatsScoring.Trending(title, Now, excludeUserId: me), 6);
    }

    [Fact]
    public void Popularity_counts_viewers_then_plays_and_skips_favourites_never_played()
    {
        TitleStats title = Title(null,
            Watched(100, plays: 3),
            Watched(2, plays: 1),
            new UserActivity { UserId = Guid.NewGuid(), Favorite = true });

        Assert.Equal((2, 4), StatsScoring.Popularity(title));
    }

    [Fact]
    public void Appreciation_without_any_signal_is_the_public_rating()
    {
        Assert.Equal(8.1, StatsScoring.Appreciation(Title(8.1))!.Value, 6);
        Assert.Null(StatsScoring.Appreciation(Title(null)));
    }

    [Fact]
    public void Appreciation_favourites_lift_a_title_above_a_better_public_rating()
    {
        TitleStats loved = Title(7.0,
            new UserActivity { UserId = Guid.NewGuid(), Favorite = true },
            new UserActivity { UserId = Guid.NewGuid(), Favorite = true });
        TitleStats acclaimed = Title(8.3);

        Assert.True(StatsScoring.Appreciation(loved) > StatsScoring.Appreciation(acclaimed));
    }

    [Fact]
    public void Appreciation_finishing_a_title_never_pulls_it_below_its_public_rating()
    {
        TitleStats title = Title(8.5, Watched(10), Watched(20), Watched(30));

        Assert.Equal(8.5, StatsScoring.Appreciation(title)!.Value, 6);
    }

    [Fact]
    public void Appreciation_a_users_own_rating_wins_over_other_signals()
    {
        UserActivity ratedLow = new UserActivity { UserId = Guid.NewGuid(), Favorite = true, Rating = 3 };

        Assert.Equal(3, StatsScoring.Vote(ratedLow, 7));
        Assert.Equal(2, StatsScoring.Vote(new UserActivity { Likes = false }, 7));
        Assert.Null(StatsScoring.Vote(new UserActivity { PlayCount = 1 }, 7));
    }

    [Fact]
    public void HasWatched_is_per_user()
    {
        Guid me = Guid.NewGuid();
        TitleStats title = Title(null, Watched(1, user: me), new UserActivity { UserId = Guid.NewGuid(), Favorite = true });

        Assert.True(title.HasWatched(me));
        Assert.False(title.HasWatched(Guid.NewGuid()));
        Assert.False(title.Users.Values.Single(x => x.UserId != me).HasWatched);
    }
}
