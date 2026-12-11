using Jellyfin.Data.Enums;
using Jellyfin.Database.Implementations.Entities;
using Jellyfin.Database.Implementations.Enums;
using Jellyfin.Plugin.HomeScreenSections.Services.Stats;
using MediaBrowser.Controller.Dto;
using MediaBrowser.Controller.Entities;
using MediaBrowser.Controller.Library;

namespace Jellyfin.Plugin.HomeScreenSections.HomeScreen.Sections.ServerStats;

/// <summary>Top 10 ranked by how many people watched recently, shown with big rank numbers.</summary>
public abstract class TrendingSectionBase : ServerStatsSectionBase
{
    protected TrendingSectionBase(IUserManager userManager, IDtoService dtoService, ILibraryManager libraryManager, ServerWatchStatsService stats)
        : base(userManager, dtoService, libraryManager, stats)
    {
    }

    protected abstract bool Series { get; }

    protected override int ItemCount => 10;

    // A ranking: hiding what the user watched would make the numbers lie.
    protected override bool AllowHideWatched => false;

    protected override string? ContainerClass => "hss-top-ten";

    protected override IEnumerable<TitleStats> GetCandidates(User user, IReadOnlyDictionary<Guid, TitleStats> titles)
        => titles.Values.Where(x => x.IsSeries == Series);

    protected override double Score(TitleStats title, User user, DateTime nowUtc)
        => StatsScoring.Trending(title, nowUtc);
}

public class TrendingMoviesSection : TrendingSectionBase
{
    public TrendingMoviesSection(IUserManager userManager, IDtoService dtoService, ILibraryManager libraryManager, ServerWatchStatsService stats)
        : base(userManager, dtoService, libraryManager, stats)
    {
    }

    public override string? Section => "TrendingMovies";

    public override string? DisplayText { get; set; } = "Top 10 Movies Right Now";

    public override string? AdminDescription => "A Netflix-style Top 10 of movies, ranked by how many people on this server watched them recently (the last few days count the most). Shown with big rank numbers.";

    protected override bool Series => false;
}

public class TrendingShowsSection : TrendingSectionBase
{
    public TrendingShowsSection(IUserManager userManager, IDtoService dtoService, ILibraryManager libraryManager, ServerWatchStatsService stats)
        : base(userManager, dtoService, libraryManager, stats)
    {
    }

    public override string? Section => "TrendingShows";

    public override string? DisplayText { get; set; } = "Top 10 Shows Right Now";

    public override string? AdminDescription => "A Netflix-style Top 10 of shows, ranked by how many people on this server watched them recently (the last few days count the most). Shown with big rank numbers.";

    protected override bool Series => true;
}

/// <summary>Watched by the most people on the server, all time.</summary>
public class MostWatchedSection : ServerStatsSectionBase
{
    public MostWatchedSection(IUserManager userManager, IDtoService dtoService, ILibraryManager libraryManager, ServerWatchStatsService stats)
        : base(userManager, dtoService, libraryManager, stats)
    {
    }

    public override string? Section => "MostWatched";

    public override string? DisplayText { get; set; } = "Most Watched";

    public override string? AdminDescription => "The movies and shows watched by the most people on this server, all time.";

    protected override IEnumerable<TitleStats> GetCandidates(User user, IReadOnlyDictionary<Guid, TitleStats> titles) => titles.Values;

    protected override double Score(TitleStats title, User user, DateTime nowUtc)
    {
        (int viewers, int plays) = StatsScoring.Popularity(title);

        // Viewers first; total plays only break ties.
        return viewers == 0 ? 0 : viewers + (Math.Min(plays, 999) / 1000.0);
    }
}

/// <summary>Best rated, mixing the server's own ratings and favourites with the public rating.</summary>
public class MostLikedSection : ServerStatsSectionBase
{
    /// <summary>Well rated titles nobody on the server has watched yet still compete, on their public rating alone.</summary>
    private const double MinCommunityRatingForUnwatched = 7.0;

    public MostLikedSection(IUserManager userManager, IDtoService dtoService, ILibraryManager libraryManager, ServerWatchStatsService stats)
        : base(userManager, dtoService, libraryManager, stats)
    {
    }

    public override string? Section => "MostLiked";

    public override string? DisplayText { get; set; } = "Most Loved";

    public override string? AdminDescription => "The best rated movies and shows, mixing this server's users' ratings and favourites with the public rating (TMDB/IMDb).";

    protected override IEnumerable<TitleStats> GetCandidates(User user, IReadOnlyDictionary<Guid, TitleStats> titles)
    {
        IReadOnlyList<BaseItem> topRated = m_libraryManager.GetItemList(new InternalItemsQuery(user)
        {
            IncludeItemTypes = new[] { BaseItemKind.Movie, BaseItemKind.Series },
            Recursive = true,
            IsVirtualItem = false,
            MinCommunityRating = MinCommunityRatingForUnwatched,
            OrderBy = new[] { (ItemSortBy.CommunityRating, SortOrder.Descending) },
            Limit = 150,
            DtoOptions = new DtoOptions(false)
        });

        IEnumerable<TitleStats> unwatched = topRated
            .Where(x => !titles.ContainsKey(x.Id))
            .Select(x => new TitleStats { ItemId = x.Id, IsSeries = x is MediaBrowser.Controller.Entities.TV.Series, CommunityRating = x.CommunityRating });

        return titles.Values.Concat(unwatched);
    }

    protected override double Score(TitleStats title, User user, DateTime nowUtc)
        => StatsScoring.Appreciation(title) ?? 0;
}

/// <summary>What the other users watched lately that this user hasn't seen.</summary>
public class PopularWithOthersSection : ServerStatsSectionBase
{
    public PopularWithOthersSection(IUserManager userManager, IDtoService dtoService, ILibraryManager libraryManager, ServerWatchStatsService stats)
        : base(userManager, dtoService, libraryManager, stats)
    {
    }

    public override string? Section => "PopularWithOthers";

    public override string? DisplayText { get; set; } = "What Others Are Watching";

    public override string? AdminDescription => "What the other users of this server watched over the last 30 days and this user hasn't seen yet.";

    // Already limited to what the user hasn't seen.
    protected override bool AllowHideWatched => false;

    protected override IEnumerable<TitleStats> GetCandidates(User user, IReadOnlyDictionary<Guid, TitleStats> titles)
        => titles.Values.Where(x => !x.HasWatched(user.Id));

    protected override double Score(TitleStats title, User user, DateTime nowUtc)
        => StatsScoring.Trending(title, nowUtc, excludeUserId: user.Id);
}
