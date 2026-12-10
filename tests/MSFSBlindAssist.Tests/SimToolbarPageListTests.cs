using MSFSBlindAssist.SimConnect;

namespace MSFSBlindAssist.Tests;

/// <summary>
/// The debugger's page list, read for the sim's toolbar and panel pages: every one of them is a
/// <c>Global/Panel.html</c> page, whatever the case of its URL, and a page id may come as a number
/// or as a string.
/// </summary>
public class SimToolbarPageListTests
{
    private const string List = """
        [
          {"id":4,"title":"Toolbar","url":"coui://html_UI/Global/Panel.html"},
          {"id":"9","title":"Wetter","url":"coui://html_ui/global/panel.HTML"},
          {"id":12,"title":"GSX","url":"coui://html_ui/InGamePanels/FSDT_GSX_Panel/FSDT_GSX_Map.html"},
          {"id":7,"title":"No url here"},
          {"id":8,"title":"Odd url","url":17}
        ]
        """;

    [Fact]
    public void PanelPages_keeps_only_Panel_html_pages()
    {
        var pages = SimToolbarPageList.PanelPages(List);

        Assert.NotNull(pages);
        Assert.Equal(new[] { new SimPanelPage(4, "Toolbar"), new SimPanelPage(9, "Wetter") }, pages);
    }

    [Theory]
    [InlineData("not json")]
    [InlineData("")]
    [InlineData("{}")]
    public void An_unreadable_list_is_null_not_empty(string json)
    {
        Assert.Null(SimToolbarPageList.PanelPages(json));
    }

    [Fact]
    public void ContainsPageId_reads_number_and_string_ids()
    {
        Assert.True(CoherentEvalClient.ContainsPageId(List, 4));
        Assert.True(CoherentEvalClient.ContainsPageId(List, 9));
        Assert.False(CoherentEvalClient.ContainsPageId(List, 5));
        Assert.False(CoherentEvalClient.ContainsPageId("not json", 9));
    }
}
