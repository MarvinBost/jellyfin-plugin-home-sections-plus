using Jellyfin.Data.Enums;
using Jellyfin.Database.Implementations.Entities;
using Jellyfin.Database.Implementations.Enums;
using Jellyfin.Plugin.HomeScreenSections.Helpers;
using MediaBrowser.Controller.Dto;
using MediaBrowser.Controller.Entities;
using MediaBrowser.Controller.Entities.Movies;
using MediaBrowser.Controller.Entities.TV;
using MediaBrowser.Controller.Library;
using Microsoft.Extensions.Logging;

namespace Jellyfin.Plugin.HomeScreenSections.Services.Stats;

/// <summary>
/// Gathers how every user of the server watches its movies and series (what they played, when, how often, their
/// favourites and ratings) and ranks titles from it. The snapshot is rebuilt in the background every
/// <see cref="SnapshotMaxAge"/>; requests never wait for it except the very first one.
/// </summary>
public class ServerWatchStatsService
{
    private static readonly TimeSpan SnapshotMaxAge = TimeSpan.FromMinutes(30);

    /// <summary>Most recent plays read per user. Older ones only matter for "most watched", where they rarely change the top.</summary>
    private const int MaxPlayedPerUser = 5000;

    /// <summary>Candidates scored before checking the requesting user can see them, so the final row is still full.</summary>
    private const int CandidatePoolSize = 200;

    private readonly IUserManager m_userManager;
    private readonly ILibraryManager m_libraryManager;
    private readonly IUserDataManager m_userDataManager;
    private readonly ILogger<ServerWatchStatsService> m_logger;
    private readonly SemaphoreSlim m_refreshLock = new SemaphoreSlim(1, 1);

    private Snapshot? m_snapshot;

    public ServerWatchStatsService(IUserManager userManager, ILibraryManager libraryManager, IUserDataManager userDataManager, ILogger<ServerWatchStatsService> logger)
    {
        m_userManager = userManager;
        m_libraryManager = libraryManager;
        m_userDataManager = userDataManager;
        m_logger = logger;
    }

    private sealed record Snapshot(DateTime ComputedAt, IReadOnlyDictionary<Guid, TitleStats> Titles);

    public IReadOnlyDictionary<Guid, TitleStats> GetTitles()
    {
        Snapshot? snapshot = m_snapshot;
        if (snapshot != null)
        {
            if (DateTime.UtcNow - snapshot.ComputedAt > SnapshotMaxAge && m_refreshLock.Wait(0))
            {
                Task.Run(() =>
                {
                    try
                    {
                        Refresh();
                    }
                    finally
                    {
                        m_refreshLock.Release();
                    }
                });
            }

            return snapshot.Titles;
        }

        m_refreshLock.Wait();
        try
        {
            if (m_snapshot == null)
            {
                Refresh();
            }
        }
        finally
        {
            m_refreshLock.Release();
        }

        return m_snapshot?.Titles ?? new Dictionary<Guid, TitleStats>();
    }

    /// <summary>
    /// Ranks titles with <paramref name="score"/> (higher first, zero or less dropped) and returns the best
    /// <paramref name="limit"/> the user can see: library access and parental controls apply, and libraries hidden from
    /// their home screen are skipped.
    /// </summary>
    public IReadOnlyList<BaseItem> Rank(User user, IEnumerable<TitleStats> candidates, Func<TitleStats, double> score, int limit, DtoOptions dtoOptions)
    {
        Guid[] rankedIds = candidates
            .Select(x => (x.ItemId, Score: score(x)))
            .Where(x => x.Score > 0)
            .OrderByDescending(x => x.Score)
            .Take(CandidatePoolSize)
            .Select(x => x.ItemId)
            .ToArray();

        if (rankedIds.Length == 0)
        {
            return Array.Empty<BaseItem>();
        }

        // Querying with the user applies their library access and parental rating limits.
        Dictionary<Guid, BaseItem> visible = m_libraryManager.GetItemList(new InternalItemsQuery(user)
            {
                ItemIds = rankedIds,
                DtoOptions = dtoOptions
            })
            .GroupBy(x => x.Id)
            .ToDictionary(x => x.Key, x => x.First());

        HashSet<Guid> hiddenLibraryIds = HiddenLibraries.GetHiddenLibraryIds(user);

        return rankedIds
            .Select(id => visible.GetValueOrDefault(id))
            .Where(x => x != null && !HiddenLibraries.IsHidden(x, hiddenLibraryIds))
            .Take(limit)
            .ToList()!;
    }

    private void Refresh()
    {
        DateTime started = DateTime.UtcNow;
        try
        {
            Dictionary<Guid, TitleStats> titles = new Dictionary<Guid, TitleStats>();

            foreach (User user in m_userManager.GetUsers().ToArray())
            {
                try
                {
                    CollectUser(user, titles);
                }
                catch (Exception e)
                {
                    m_logger.LogWarning(e, "Could not read the watch history of user {UserId} for the server statistics.", user.Id);
                }
            }

            FillCommunityRatings(titles);

            m_snapshot = new Snapshot(DateTime.UtcNow, titles);
            m_logger.LogInformation("Server watch statistics rebuilt: {Count} titles in {Elapsed} ms.", titles.Count, (int)(DateTime.UtcNow - started).TotalMilliseconds);
        }
        catch (Exception e)
        {
            m_logger.LogError(e, "Failed to rebuild the server watch statistics.");

            // Keep serving the previous snapshot, and don't retry on every request.
            m_snapshot = new Snapshot(DateTime.UtcNow, m_snapshot?.Titles ?? new Dictionary<Guid, TitleStats>());
        }
    }

    private void CollectUser(User user, Dictionary<Guid, TitleStats> titles)
    {
        DtoOptions noFields = new DtoOptions(false);
        BaseItemKind[] playable = { BaseItemKind.Movie, BaseItemKind.Episode };

        List<BaseItem> items = new List<BaseItem>();
        items.AddRange(m_libraryManager.GetItemList(new InternalItemsQuery(user)
        {
            IncludeItemTypes = playable,
            IsPlayed = true,
            Recursive = true,
            IsVirtualItem = false,
            OrderBy = new[] { (ItemSortBy.DatePlayed, SortOrder.Descending) },
            Limit = MaxPlayedPerUser,
            DtoOptions = noFields
        }));
        items.AddRange(m_libraryManager.GetItemList(new InternalItemsQuery(user)
        {
            IncludeItemTypes = playable,
            IsResumable = true,
            Recursive = true,
            IsVirtualItem = false,
            DtoOptions = noFields
        }));
        items.AddRange(m_libraryManager.GetItemList(new InternalItemsQuery(user)
        {
            IncludeItemTypes = new[] { BaseItemKind.Movie, BaseItemKind.Series },
            IsFavoriteOrLiked = true,
            Recursive = true,
            DtoOptions = noFields
        }));

        List<BaseItem> distinct = items.GroupBy(x => x.Id).Select(x => x.First()).ToList();
        if (distinct.Count == 0)
        {
            return;
        }

        Dictionary<Guid, UserItemData> userData = m_userDataManager.GetUserDataBatch(distinct, user);

        // Episodes are folded into their series: one activity per (series, user).
        Dictionary<Guid, (DateTime? LastPlayed, int Plays, int CompletedEpisodes)> episodesBySeries = new();
        Dictionary<Guid, UserItemData> seriesData = new();

        foreach (BaseItem item in distinct)
        {
            if (!userData.TryGetValue(item.Id, out UserItemData? data))
            {
                continue;
            }

            switch (item)
            {
                case Movie:
                    Add(titles, item.Id, false, new UserActivity
                    {
                        UserId = user.Id,
                        LastPlayed = data.LastPlayedDate,
                        PlayCount = data.PlayCount,
                        Completed = data.Played,
                        Favorite = data.IsFavorite,
                        Rating = data.Rating,
                        Likes = data.Likes
                    });
                    break;

                case Episode episode when episode.SeriesId != Guid.Empty:
                    episodesBySeries.TryGetValue(episode.SeriesId, out var acc);
                    episodesBySeries[episode.SeriesId] = (
                        Max(acc.LastPlayed, data.LastPlayedDate),
                        acc.Plays + data.PlayCount,
                        acc.CompletedEpisodes + (data.Played ? 1 : 0));
                    break;

                case Series:
                    seriesData[item.Id] = data;
                    break;
            }
        }

        foreach (Guid seriesId in episodesBySeries.Keys.Union(seriesData.Keys))
        {
            episodesBySeries.TryGetValue(seriesId, out var episodes);
            seriesData.TryGetValue(seriesId, out UserItemData? series);

            Add(titles, seriesId, true, new UserActivity
            {
                UserId = user.Id,
                LastPlayed = episodes.LastPlayed,
                PlayCount = episodes.Plays,
                Completed = episodes.CompletedEpisodes >= StatsScoring.CompletedSeriesEpisodes,
                Favorite = series?.IsFavorite ?? false,
                Rating = series?.Rating,
                Likes = series?.Likes
            });
        }
    }

    private static void Add(Dictionary<Guid, TitleStats> titles, Guid itemId, bool isSeries, UserActivity activity)
    {
        if (!titles.TryGetValue(itemId, out TitleStats? title))
        {
            title = new TitleStats { ItemId = itemId, IsSeries = isSeries };
            titles[itemId] = title;
        }

        title.Users[activity.UserId] = activity;
    }

    private void FillCommunityRatings(Dictionary<Guid, TitleStats> titles)
    {
        foreach (Guid[] chunk in titles.Keys.Chunk(500))
        {
            foreach (BaseItem item in m_libraryManager.GetItemList(new InternalItemsQuery { ItemIds = chunk, DtoOptions = new DtoOptions(false) }))
            {
                if (titles.TryGetValue(item.Id, out TitleStats? title))
                {
                    title.CommunityRating = item.CommunityRating;
                }
            }
        }
    }

    private static DateTime? Max(DateTime? a, DateTime? b)
    {
        if (a == null)
        {
            return b;
        }

        return b == null || a > b ? a : b;
    }
}
