namespace Jellyfin.Plugin.HomeScreenSections.Services.Stats;

/// <summary>What one user did with one title (a movie, or a series through its episodes).</summary>
public sealed record UserActivity
{
    public Guid UserId { get; init; }

    /// <summary>Last time the user played it (any episode, for a series). UTC.</summary>
    public DateTime? LastPlayed { get; init; }

    public int PlayCount { get; init; }

    /// <summary>Movie watched to the end, or at least <see cref="StatsScoring.CompletedSeriesEpisodes"/> episodes finished.</summary>
    public bool Completed { get; init; }

    public bool Favorite { get; init; }

    /// <summary>The user's own rating, 0 to 10, if they gave one.</summary>
    public double? Rating { get; init; }

    public bool? Likes { get; init; }

    /// <summary>The user has at least started it.</summary>
    public bool HasWatched => PlayCount > 0 || Completed || LastPlayed.HasValue;
}

/// <summary>Everything the server knows about how its users watch one title.</summary>
public sealed class TitleStats
{
    public Guid ItemId { get; init; }

    public bool IsSeries { get; init; }

    /// <summary>Public rating (TMDB/IMDb), 0 to 10.</summary>
    public double? CommunityRating { get; set; }

    public Dictionary<Guid, UserActivity> Users { get; } = new Dictionary<Guid, UserActivity>();

    public bool HasWatched(Guid userId) => Users.TryGetValue(userId, out UserActivity? activity) && activity.HasWatched;
}

/// <summary>
/// The rankings behind the Netflix-style sections. Pure functions over <see cref="TitleStats"/>, so they can be tested
/// without a server.
/// </summary>
public static class StatsScoring
{
    /// <summary>Episodes a user must finish before a series counts as completed for them.</summary>
    public const int CompletedSeriesEpisodes = 3;

    /// <summary>Only plays this recent count towards the trending and "what others watch" rankings.</summary>
    public const int TrendingWindowDays = 30;

    /// <summary>A play loses half its weight every this many days, so this week counts the most.</summary>
    public const double TrendingHalfLifeDays = 7;

    /// <summary>Public rating assumed for a title that has none.</summary>
    public const double DefaultPrior = 6.0;

    /// <summary>How many server votes the public rating is worth.</summary>
    public const double PriorWeight = 2;

    /// <summary>
    /// Trending score: each user who played the title in the last <see cref="TrendingWindowDays"/> days adds a weight that
    /// halves every <see cref="TrendingHalfLifeDays"/> days. One viewer per user, however many times they played it.
    /// </summary>
    public static double Trending(TitleStats title, DateTime nowUtc, Guid? excludeUserId = null)
    {
        double score = 0;
        foreach (UserActivity activity in title.Users.Values)
        {
            if (activity.UserId == excludeUserId || activity.LastPlayed is not DateTime lastPlayed)
            {
                continue;
            }

            double ageDays = Math.Max(0, (nowUtc - lastPlayed).TotalDays);
            if (ageDays > TrendingWindowDays)
            {
                continue;
            }

            score += Math.Pow(0.5, ageDays / TrendingHalfLifeDays);
        }

        return score;
    }

    /// <summary>Most watched: number of distinct users who watched it, then total plays to break ties.</summary>
    public static (int Viewers, int Plays) Popularity(TitleStats title)
    {
        int viewers = 0;
        int plays = 0;
        foreach (UserActivity activity in title.Users.Values)
        {
            if (!activity.HasWatched)
            {
                continue;
            }

            viewers++;
            plays += Math.Max(1, activity.PlayCount);
        }

        return (viewers, plays);
    }

    /// <summary>
    /// What one user's behaviour says about a title, on a 0 to 10 scale, or null when it says nothing: their own rating
    /// first, then a favourite (10), a like (8) or dislike (2). Finishing it is a mild endorsement that never pulls a
    /// title below its public rating.
    /// </summary>
    public static double? Vote(UserActivity activity, double prior)
    {
        if (activity.Rating is double rating)
        {
            return Math.Clamp(rating, 0, 10);
        }

        if (activity.Favorite)
        {
            return 10;
        }

        if (activity.Likes == true)
        {
            return 8;
        }

        if (activity.Likes == false)
        {
            return 2;
        }

        if (activity.Completed)
        {
            return Math.Max(prior, 7);
        }

        return null;
    }

    /// <summary>
    /// Most loved: Bayesian average of the server's votes, starting from the public rating worth
    /// <see cref="PriorWeight"/> votes. Null when there is neither a public rating nor any vote.
    /// </summary>
    public static double? Appreciation(TitleStats title)
    {
        double prior = title.CommunityRating ?? DefaultPrior;
        double sum = 0;
        int count = 0;

        foreach (UserActivity activity in title.Users.Values)
        {
            if (Vote(activity, prior) is double vote)
            {
                sum += vote;
                count++;
            }
        }

        if (count == 0 && title.CommunityRating == null)
        {
            return null;
        }

        return ((PriorWeight * prior) + sum) / (PriorWeight + count);
    }
}
