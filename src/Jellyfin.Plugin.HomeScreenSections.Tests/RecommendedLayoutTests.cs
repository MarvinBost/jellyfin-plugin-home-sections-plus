using System.Runtime.CompilerServices;
using Jellyfin.Plugin.HomeScreenSections.Configuration;
using Jellyfin.Plugin.HomeScreenSections.HomeScreen.Sections;
using Jellyfin.Plugin.HomeScreenSections.Library;
using Xunit;

namespace Jellyfin.Plugin.HomeScreenSections.Tests;

public class RecommendedLayoutTests
{
    private static int Order(string sectionId) => RecommendedLayout.Entries.Single(x => x.SectionId == sectionId).OrderIndex;

    [Fact]
    public void Every_built_in_section_has_a_place()
    {
        // Section ids are constant expression-bodied properties, readable without running the constructors.
        string[] builtIn = typeof(IHomeScreenSection).Assembly.GetTypes()
            .Where(x => typeof(IHomeScreenSection).IsAssignableFrom(x) && !x.IsAbstract && !x.IsInterface)
            .Where(x => x != typeof(PluginDefinedSection) && x != typeof(TopTenSection))
            .Select(x => ((IHomeScreenSection)RuntimeHelpers.GetUninitializedObject(x)).Section!)
            .ToArray();

        Assert.NotEmpty(builtIn);
        Assert.Empty(builtIn.Except(RecommendedLayout.Entries.Select(x => x.SectionId)));
    }

    [Fact]
    public void Order_numbers_are_unique_so_nothing_is_shuffled()
    {
        Assert.Equal(RecommendedLayout.Entries.Count, RecommendedLayout.Entries.Select(x => x.OrderIndex).Distinct().Count());
        Assert.Equal(RecommendedLayout.Entries.Count, RecommendedLayout.Entries.Select(x => x.SectionId).Distinct().Count());
    }

    [Fact]
    public void Movies_come_first_then_shows_each_led_by_their_top_10()
    {
        Assert.Equal("TrendingMovies", RecommendedLayout.Entries.MinBy(x => x.OrderIndex)!.SectionId);

        Assert.True(Order("RecentlyAddedMovies") < Order("TrendingShows"));
        Assert.True(Order("TrendingShows") < Order("NextUp"));
        Assert.True(Order("NextUp") < Order("RecentlyAddedShows"));
        Assert.True(Order("RecentlyAddedShows") < Order("MostLiked"));
    }
}
