using Jellyfin.Plugin.HomeScreenSections.Library;

namespace Jellyfin.Plugin.HomeScreenSections.Configuration;

/// <summary>
/// The default, Netflix-like home screen: movies first (their Top 10 leading), then shows (their Top 10 leading), then
/// the mixed rows, music and books, and the library tiles last. Applied to new installs and to sections that have no
/// settings yet, and on demand from the admin page.
/// </summary>
public static class RecommendedLayout
{
    /// <param name="SectionId">Section id.</param>
    /// <param name="Enabled">Shown by default.</param>
    /// <param name="LowerLimit">Fewest rows for a section that creates several (Genre, Because You Watched...).</param>
    /// <param name="UpperLimit">Exclusive upper bound of the random row count, as the plugin draws it; 3 gives 1 or 2 rows.</param>
    public sealed record Entry(string SectionId, bool Enabled = true, int LowerLimit = 1, int UpperLimit = 1)
    {
        public int OrderIndex { get; init; }
    }

    public static IReadOnlyList<Entry> Entries { get; } = Number(new[]
    {
        // Movies
        new Entry("TrendingMovies"),
        new Entry("ContinueWatching"),
        new Entry("RecentlyAddedMovies"),
        new Entry("BecauseYouWatched", UpperLimit: 3),
        new Entry("LatestMovies"),
        new Entry("Genre", UpperLimit: 3),
        new Entry("FinishTheseCollections"),
        new Entry("DiscoverMovies"),
        new Entry("UpcomingMovies"),

        // Shows
        new Entry("TrendingShows"),
        new Entry("NextUp"),
        new Entry("RecentlyAddedShows"),
        new Entry("LatestShows"),
        new Entry("DiscoverTV"),
        new Entry("UpcomingShows"),

        // Everything else
        new Entry("PopularWithOthers"),
        new Entry("MostLiked"),
        new Entry("MostWatched"),
        new Entry("HiddenGems"),
        new Entry("MyList"),
        new Entry("WatchAgain"),
        new Entry("Studio", UpperLimit: 3),
        new Entry("Decade"),
        new Entry("Starring"),
        new Entry("DirectedBy"),
        new Entry("Discover"),
        new Entry("MyJellyseerrRequests"),
        new Entry("CollectionsSection"),
        new Entry("LiveTV"),

        // Music and books: empty rows are hidden, so they only show on servers that have such libraries.
        new Entry("RecentlyAddedAlbums"),
        new Entry("LatestAlbums"),
        new Entry("RecentlyAddedArtists"),
        new Entry("RecentlyAddedMusicVideos"),
        new Entry("LatestMusicVideo"),
        new Entry("UpcomingMusic"),
        new Entry("RecentlyAddedBooks"),
        new Entry("LatestBooks"),
        new Entry("RecentlyAddedAudioBooks"),
        new Entry("LatestAudioBooks"),
        new Entry("UpcomingBooks"),

        new Entry("MyMedia"),

        // Duplicates of rows above, off by default.
        new Entry("ContinueWatchingNextUp", Enabled: false),
        new Entry("RecentlyAddedInLibrary", Enabled: false)
    });

    /// <summary>Settings for every registered section following the recommended layout; unknown sections go last.</summary>
    public static SectionSettings[] CreateSettings(IEnumerable<IHomeScreenSection> registeredSections)
    {
        Dictionary<string, Entry> entries = Entries.ToDictionary(x => x.SectionId);
        int nextUnknownOrder = Entries.Max(x => x.OrderIndex) + 10;

        return registeredSections
            .Where(x => x.Section != null)
            .Select(section =>
            {
                HomeScreenSectionInfo info = section.GetInfo();
                Entry entry = entries.GetValueOrDefault(section.Section!) ?? new Entry(section.Section!) { OrderIndex = (nextUnknownOrder += 10) };

                return new SectionSettings
                {
                    SectionId = section.Section!,
                    Enabled = entry.Enabled,
                    AllowUserOverride = true,
                    LowerLimit = entry.LowerLimit,
                    UpperLimit = Math.Min(entry.UpperLimit, Math.Max(1, info.Limit)),
                    OrderIndex = entry.OrderIndex,
                    ViewMode = info.ViewMode ?? SectionViewMode.Landscape
                };
            })
            .OrderBy(x => x.OrderIndex)
            .ToArray();
    }

    private static IReadOnlyList<Entry> Number(Entry[] entries)
    {
        // Distinct order numbers: sections sharing one are shuffled among themselves, which is what made the old default random.
        return entries.Select((x, i) => x with { OrderIndex = (i + 1) * 10 }).ToArray();
    }
}
