using Jellyfin.Database.Implementations.Entities;
using Jellyfin.Plugin.HomeScreenSections.Configuration;
using Jellyfin.Plugin.HomeScreenSections.Library;
using Jellyfin.Plugin.HomeScreenSections.Model.Dto;
using Jellyfin.Plugin.HomeScreenSections.Services.Stats;
using MediaBrowser.Controller.Dto;
using MediaBrowser.Controller.Entities;
using MediaBrowser.Controller.Library;
using MediaBrowser.Model.Dto;
using MediaBrowser.Model.Entities;
using MediaBrowser.Model.Querying;
using Microsoft.AspNetCore.Http;

namespace Jellyfin.Plugin.HomeScreenSections.HomeScreen.Sections.ServerStats;

/// <summary>
/// A Netflix-style row ranked from how all the users of the server watch (see <see cref="ServerWatchStatsService"/>).
/// </summary>
public abstract class ServerStatsSectionBase : IHomeScreenSection
{
    protected readonly IUserManager m_userManager;
    protected readonly IDtoService m_dtoService;
    protected readonly ILibraryManager m_libraryManager;
    protected readonly ServerWatchStatsService m_stats;

    protected ServerStatsSectionBase(IUserManager userManager, IDtoService dtoService, ILibraryManager libraryManager, ServerWatchStatsService stats)
    {
        m_userManager = userManager;
        m_dtoService = dtoService;
        m_libraryManager = libraryManager;
        m_stats = stats;
    }

    public abstract string? Section { get; }

    public abstract string? DisplayText { get; set; }

    public abstract string? AdminDescription { get; }

    public int? Limit => 1;

    public string? Route => null;

    public string? AdditionalData { get; set; }

    public object? OriginalPayload => null;

    /// <summary>Items shown in the row.</summary>
    protected virtual int ItemCount => 20;

    /// <summary>Whether the admin can hide items the user already watched.</summary>
    protected virtual bool AllowHideWatched => true;

    protected virtual string? ContainerClass => null;

    /// <summary>The titles worth ranking for this user.</summary>
    protected abstract IEnumerable<TitleStats> GetCandidates(User user, IReadOnlyDictionary<Guid, TitleStats> titles);

    /// <summary>Higher is better; zero or less leaves the title out.</summary>
    protected abstract double Score(TitleStats title, User user, DateTime nowUtc);

    public QueryResult<BaseItemDto> GetResults(HomeScreenSectionPayload payload, IQueryCollection queryCollection)
    {
        User? user = m_userManager.GetUserById(payload.UserId);
        if (user == null)
        {
            return new QueryResult<BaseItemDto>();
        }

        DtoOptions dtoOptions = new DtoOptions
        {
            Fields = new List<ItemFields>
            {
                ItemFields.PrimaryImageAspectRatio,
                ItemFields.Path,
                ItemFields.DateCreated
            },
            ImageTypeLimit = 1,
            ImageTypes = new List<ImageType>
            {
                ImageType.Primary,
                ImageType.Thumb,
                ImageType.Backdrop
            }
        };

        IReadOnlyDictionary<Guid, TitleStats> titles = m_stats.GetTitles();
        IEnumerable<TitleStats> candidates = GetCandidates(user, titles);

        bool hideWatched = AllowHideWatched && HomeScreenSectionsPlugin.Instance?.Configuration.SectionSettings
            .FirstOrDefault(x => x.SectionId == Section)?.HideWatchedItems == true;
        if (hideWatched)
        {
            candidates = candidates.Where(x => !x.HasWatched(user.Id));
        }

        DateTime now = DateTime.UtcNow;
        IReadOnlyList<BaseItem> items = m_stats.Rank(user, candidates, x => Score(x, user, now), ItemCount, dtoOptions);

        return new QueryResult<BaseItemDto>(m_dtoService.GetBaseItemDtos(items, dtoOptions, user));
    }

    public IEnumerable<IHomeScreenSection> CreateInstances(Guid? userId, int instanceCount)
    {
        yield return this;
    }

    public HomeScreenSectionInfo GetInfo()
    {
        return new HomeScreenSectionInfo
        {
            Section = Section,
            DisplayText = DisplayText,
            AdditionalData = AdditionalData,
            Route = Route,
            Limit = Limit ?? 1,
            OriginalPayload = OriginalPayload,
            ContainerClass = ContainerClass,
            ViewMode = SectionViewMode.Portrait,
            AllowHideWatched = AllowHideWatched,
            PluginConfigurationOptions = Array.Empty<PluginConfigurationOption>()
        };
    }
}
