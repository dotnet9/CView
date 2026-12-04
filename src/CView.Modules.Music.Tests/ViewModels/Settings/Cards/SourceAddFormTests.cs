using CView.Modules.Music.Domain.Sources;
using CView.Modules.Music.TestSupport;
using CView.Modules.Music.ViewModels.Events;
using CView.Modules.Music.ViewModels.Radio;
using CView.Modules.Music.ViewModels.Settings.Cards;
using Xunit;

namespace CView.Modules.Music.Tests.ViewModels.Settings.Cards;

/// <summary>
/// 「添加音源」表单:输入校验(必填 / 合法 / 不重复)留在表单里,入库与拉取交源清单;
/// 成功清空、没过把原因写进 Hint。文案走资源,这里没注册语言插件,断言看键名。
/// </summary>
public sealed class SourceAddFormTests : IDisposable
{
    private readonly MusicTestLibrary _lib = new();
    private readonly List<MusicSourcesChangedEvent> _changes = [];

    public SourceAddFormTests() => _lib.Bus.Subscribe<MusicSourcesChangedEvent>(Capture);

    public void Dispose()
    {
        _lib.Bus.Unsubscribe<MusicSourcesChangedEvent>(Capture);
        _lib.Dispose();
    }

    private void Capture(MusicSourcesChangedEvent e) => _changes.Add(e);

    private SourceAddForm NewForm() => new(_lib.SourceList);

    [Fact]
    public void Chips_ListTheFourKinds_M3uSelectedByDefault()
    {
        var form = NewForm();

        Assert.Equal(
            new[] { MusicSourceKinds.M3u, MusicSourceKinds.RadioBrowser, MusicSourceKinds.GdMusic, MusicSourceKinds.MusicApi },
            form.KindChips.Select(c => c.Key));
        Assert.Equal(MusicSourceKinds.M3u, form.Kind);
        Assert.Equal(MusicSourceKinds.M3u, form.KindChips.Single(c => c.IsCurrent).Key);
        Assert.All(form.KindChips, chip => Assert.Same(form.SelectKindCommand, chip.Command));
    }

    [Fact]
    public void PickingAChip_SwitchesTheKind_AndMovesTheHighlight()
    {
        var form = NewForm();

        form.SelectKindCommand.Execute(MusicSourceKinds.MusicApi);

        Assert.Equal(MusicSourceKinds.MusicApi, form.Kind);
        Assert.Equal(MusicSourceKinds.MusicApi, form.KindChips.Single(c => c.IsCurrent).Key);
    }

    [Fact]
    public async Task Submit_NoAddress_ReportsRequired_AndAddsNothing()
    {
        var form = NewForm();
        form.Url = "   ";

        var error = await form.SubmitAsync();

        Assert.Contains("SourceUrlRequired", error);
        Assert.Equal(error, form.Hint);
        Assert.True(form.HasHint);
        Assert.Empty(_lib.Database.GetSources());
        Assert.Empty(_changes);
    }

    [Theory]
    [InlineData("not-a-url")]
    [InlineData("example.com/list.m3u")]
    [InlineData("ftp://example.com/list.m3u")]
    [InlineData("file:///E:/Music/radio/list.m3u")] // 在线音源不认本地清单
    public async Task Submit_BadAddress_ReportsInvalid_AndAddsNothing(string url)
    {
        var form = NewForm();
        form.Url = url;

        var error = await form.SubmitAsync();

        Assert.Contains("SourceUrlInvalid", error);
        Assert.Equal(error, form.Hint);
        Assert.Empty(_lib.Database.GetSources());
    }

    [Fact]
    public async Task Submit_SearchSource_NamesItAfterTheHost_AndClearsTheForm()
    {
        var form = NewForm();
        form.Url = "  http://127.0.0.1:9/api  ";
        form.SelectKindCommand.Execute(MusicSourceKinds.MusicApi);

        var error = await form.SubmitAsync();

        Assert.Equal(string.Empty, error);
        var source = Assert.Single(_lib.Database.GetSources());
        Assert.Equal("127.0.0.1", source.Name);
        Assert.Equal(MusicSourceKinds.MusicApi, source.Kind);
        Assert.Equal("http://127.0.0.1:9/api", source.Url);
        Assert.Single(_changes); // 宿主据此重建侧栏
        Assert.Equal(string.Empty, form.Name);
        Assert.Equal(string.Empty, form.Url);
        Assert.False(form.HasHint);
        Assert.Equal(MusicSourceKinds.MusicApi, form.Kind); // 类型留着上次的选择
    }

    [Fact]
    public async Task Submit_RadioSource_KeepsTheGivenName_EvenWhenThePullFails()
    {
        var form = NewForm();
        form.Name = "坏台";
        form.Url = "http://127.0.0.1:9/broken.m3u";

        var error = await form.SubmitAsync();

        Assert.Equal(string.Empty, error); // 入库成了就算添加成功;拉取失败落在源的在线状态上
        var source = Assert.Single(_lib.Database.GetSources());
        Assert.Equal("坏台", source.Name);
        Assert.Equal(MusicSourceKinds.M3u, source.Kind);
        Assert.Equal(MusicSourceStatus.Failed, _lib.SourceList.StatusOf(source.Id));
        Assert.Contains("SourceAddedPullFailedFormat", _lib.Module.StatusLine);
    }

    [Fact]
    public async Task Submit_SameKindAndAddressAlreadyThere_RejectsAsDuplicate()
    {
        _lib.Database.AddSource("旧源", "http://127.0.0.1:9/list.m3u", "m3u");
        var form = NewForm();
        form.Name = "新源";
        form.Url = "http://127.0.0.1:9/list.m3u";

        var error = await form.SubmitAsync();

        Assert.Contains("SourceExistsFormat", error);
        Assert.Equal(error, form.Hint);
        Assert.Equal("新源", form.Name); // 没过:输入留着让人改
        Assert.Equal("http://127.0.0.1:9/list.m3u", form.Url);
        Assert.Single(_lib.Database.GetSources());
        Assert.Empty(_changes);
    }

    [Fact]
    public async Task Submit_SameAddressButAnotherKind_IsAnotherSource()
    {
        _lib.Database.AddSource("电台清单", "http://127.0.0.1:9/feed", "m3u");
        var form = NewForm();
        form.Url = "http://127.0.0.1:9/feed";
        form.SelectKindCommand.Execute(MusicSourceKinds.MusicApi);

        Assert.Equal(string.Empty, await form.SubmitAsync());

        Assert.Equal(2, _lib.Database.GetSources().Count);
    }

    [Fact]
    public async Task EditingTheAddress_RetiresThePreviousHint()
    {
        var form = NewForm();
        form.Url = "abc";
        await form.SubmitAsync();
        Assert.True(form.HasHint);

        form.Url = "https://example.com/list.m3u";

        Assert.Equal(string.Empty, form.Hint);
        Assert.False(form.HasHint);
    }
}
