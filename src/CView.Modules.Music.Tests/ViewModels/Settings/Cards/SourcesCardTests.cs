using System.ComponentModel;
using CView.Modules.Music.Domain.Sources;
using CView.Modules.Music.Infrastructure.Sources;
using CView.Modules.Music.TestSupport;
using CView.Modules.Music.ViewModels.Radio;
using CView.Modules.Music.ViewModels.Settings.Cards;
using Xunit;

namespace CView.Modules.Music.Tests.ViewModels.Settings.Cards;

/// <summary>
/// 设置页「在线音源」卡的编排:行就是源清单的行;「添加…」展开 / 收起表单;提交成了才收起;
/// 重拉、删除都落到源清单上。
/// </summary>
public sealed class SourcesCardTests : IDisposable
{
    private readonly MusicTestLibrary _lib = new();

    public void Dispose() => _lib.Dispose();

    private SourcesCard NewCard() => new(_lib.SourceList);

    [Fact]
    public void Rows_AreTheSourceListsOwnRows()
    {
        _lib.SeedTwoStationSources();
        _lib.SourceList.ReloadRows();
        var card = NewCard();

        Assert.Same(_lib.SourceList.Rows, card.Rows);
        Assert.Equal(2, card.Rows.Count);
    }

    [Fact]
    public void TheFormStartsClosed_AndAddOpensIt()
    {
        var card = NewCard();

        card.AddCommand.Execute(null);

        Assert.True(card.IsAdding);
    }

    [Fact]
    public void ClickingAddAgain_WhileOpen_CancelsAndClearsWhatWasTyped()
    {
        var card = NewCard();
        card.AddCommand.Execute(null);
        card.Form.Url = "http://127.0.0.1:9/a.m3u";

        card.AddCommand.Execute(null);

        Assert.False(card.IsAdding);
        Assert.Equal(string.Empty, card.Form.Url);
    }

    [Fact]
    public void Cancel_ClosesTheFormAndClearsIt()
    {
        var card = NewCard();
        card.AddCommand.Execute(null);
        card.Form.Name = "随手写的";

        card.CancelCommand.Execute(null);

        Assert.False(card.IsAdding);
        Assert.Equal(string.Empty, card.Form.Name);
    }

    [Fact]
    public async Task Submit_AddsTheSource_AndClosesTheForm()
    {
        var card = NewCard();
        card.AddCommand.Execute(null);
        card.Form.Name = "新台";
        card.Form.Url = "http://127.0.0.1:9/new.m3u";

        await card.SubmitCommand.ExecuteAsync(null);

        Assert.False(card.IsAdding);
        var source = Assert.Single(_lib.Database.GetSources());
        Assert.Equal("新台", source.Name);
        Assert.Contains(card.Rows, row => row.Source.Id == source.Id);
    }

    [Fact]
    public async Task Submit_WhenRejected_KeepsTheFormOpenWithTheReason()
    {
        var card = NewCard();
        card.AddCommand.Execute(null);
        card.Form.Url = "abc";

        await card.SubmitCommand.ExecuteAsync(null);

        Assert.True(card.IsAdding);
        Assert.Contains("SourceUrlInvalid", card.Form.Hint);
        Assert.Empty(_lib.Database.GetSources());
    }

    [Fact]
    public void Refresh_RereadsTheSourceTable()
    {
        var card = NewCard();
        Assert.Empty(card.Rows); // 卡建好后库里才加的源

        _lib.Database.AddSource("后加的", "http://127.0.0.1:9/late.m3u", "m3u");

        card.Refresh();

        Assert.Equal("后加的", Assert.Single(card.Rows).Name);
    }

    [Fact]
    public async Task RefreshAll_PullsEverySource_AndMirrorsBusyWhileItRuns()
    {
        _lib.Database.AddSource("源", "http://127.0.0.1:9/list.m3u", "m3u");
        var card = NewCard();
        var raised = new List<string?>();
        card.PropertyChanged += (_, e) => raised.Add(e.PropertyName);

        await card.RefreshAllCommand.ExecuteAsync(null);

        Assert.Contains("PullDoneFormat", _lib.Module.StatusLine);
        Assert.False(card.IsBusy);
        Assert.Contains(nameof(SourcesCard.IsBusy), raised); // 进行中 / 结束各通知一次,键面才知道何时可点
    }

    [Fact]
    public void RemoveSource_DropsItFromTheList()
    {
        var source = _lib.Database.AddSource("要删的", "http://127.0.0.1:9/gone.m3u", "m3u");
        var card = NewCard();
        card.Refresh();
        Assert.Single(card.Rows);

        card.RemoveSource(source.Id);

        Assert.Empty(card.Rows);
        Assert.Empty(_lib.Database.GetSources());
    }

    [Fact]
    public async Task AddingFromTheForm_MakesTheCardBusy_UntilThePullIsDone()
    {
        var card = NewCard();
        card.AddCommand.Execute(null);
        card.Form.Url = "http://127.0.0.1:9/slow.m3u";
        var busySeen = false;
        card.PropertyChanged += BusyWatcher;

        await card.SubmitCommand.ExecuteAsync(null);

        Assert.True(busySeen);
        Assert.False(card.IsBusy);

        void BusyWatcher(object? sender, PropertyChangedEventArgs e)
        {
            if (e.PropertyName == nameof(SourcesCard.IsBusy) && card.IsBusy)
            {
                busySeen = true;
            }
        }
    }
}
