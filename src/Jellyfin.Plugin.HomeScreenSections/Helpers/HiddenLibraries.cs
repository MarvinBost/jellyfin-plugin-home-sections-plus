using Jellyfin.Data;
using Jellyfin.Database.Implementations.Enums;
using MediaBrowser.Controller.Entities;
using MediaBrowser.Controller.Entities.Movies;
using MediaBrowser.Controller.Library;
using MediaBrowser.Model.Dto;
using MediaBrowser.Model.Querying;

namespace Jellyfin.Plugin.HomeScreenSections.Helpers;

/// <summary>
/// Libraries a user has hidden from their home screen in their profile (Home settings): a library unchecked in
/// "Show in My Media" or in "Show in Latest Media" must not appear anywhere on the home screen, neither as a tile nor
/// through any section's content. The library's own page is untouched: this only filters home screen output.
/// </summary>
public static class HiddenLibraries
{
    public static HashSet<Guid> GetHiddenLibraryIds(User? user)
    {
        if (user == null)
        {
            return new HashSet<Guid>();
        }

        HashSet<Guid> hidden = new HashSet<Guid>(user.GetPreferenceValues<Guid>(PreferenceKind.MyMediaExcludes));
        hidden.UnionWith(user.GetPreferenceValues<Guid>(PreferenceKind.LatestItemExcludes));
        hidden.Remove(Guid.Empty);
        return hidden;
    }

    /// <summary>
    /// True when the item is one of the hidden libraries, or lives inside one. A collection (box set) is hidden when every
    /// item it contains is hidden. Items that aren't part of the library (Discover, Upcoming, other plugins) are kept.
    /// </summary>
    public static bool IsHidden(BaseItem? item, IReadOnlySet<Guid> hiddenLibraryIds)
    {
        if (item == null || hiddenLibraryIds.Count == 0)
        {
            return false;
        }

        if (hiddenLibraryIds.Contains(item.Id))
        {
            return true;
        }

        if (item is BoxSet boxSet)
        {
            List<BaseItem> children = boxSet.GetLinkedChildren();
            return children.Count > 0 && children.All(x => IsHidden(x, hiddenLibraryIds));
        }

        BaseItem? topParent = item.GetTopParent();
        if (topParent != null && hiddenLibraryIds.Contains(topParent.Id))
        {
            return true;
        }

        // An item can sit in a library through a grouped/merged view; the ancestors cover those cases.
        return item.GetAncestorIds().Any(hiddenLibraryIds.Contains);
    }

    public static bool IsHidden(Guid itemId, ILibraryManager libraryManager, IReadOnlySet<Guid> hiddenLibraryIds)
    {
        if (itemId == Guid.Empty || hiddenLibraryIds.Count == 0)
        {
            return false;
        }

        return hiddenLibraryIds.Contains(itemId) || IsHidden(libraryManager.GetItemById(itemId), hiddenLibraryIds);
    }

    /// <summary>
    /// Last line of defence, applied to every section's results: drops the items that come from a hidden library.
    /// </summary>
    public static QueryResult<BaseItemDto> Filter(QueryResult<BaseItemDto> result, User? user, ILibraryManager libraryManager)
    {
        HashSet<Guid> hidden = GetHiddenLibraryIds(user);
        if (hidden.Count == 0 || result.Items == null || result.Items.Count == 0)
        {
            return result;
        }

        BaseItemDto[] kept = result.Items.Where(x => !IsHidden(x.Id, libraryManager, hidden)).ToArray();
        if (kept.Length == result.Items.Count)
        {
            return result;
        }

        return new QueryResult<BaseItemDto>(kept);
    }
}
