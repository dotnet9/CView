using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Windows.Input;
using CView.Modules.Music.ViewModels.Radio;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace CView.Modules.Music.ViewModels.Settings.Cards;

/// <summary>
/// 设置页「在线音源」卡(原型 .settings-card「在线音源」):一行行源行(状态点 + 名字 / 说明 + 「已连接」或「重拉」)、
/// 「添加音源」(点「添加…」才展开表单)、「重拉全部源」。源本身归 <see cref="MusicSourceListViewModel" />:
/// 这里只编排这张卡——行就是清单的行对象(与电台页「我的电台源」同一批,状态两处同步),增删拉都走清单。
/// </summary>
public sealed class SourcesCard : ObservableObject, IDisposable
{
    private readonly MusicSourceListViewModel _sources;
    private bool _isAdding;

    public SourcesCard(MusicSourceListViewModel sources)
    {
        _sources = sources;
        Form = new SourceAddForm(sources);
        AddCommand = new RelayCommand(ToggleAddForm);
        CancelCommand = new RelayCommand(CancelAddForm);
        SubmitCommand = new AsyncRelayCommand(SubmitAsync);
        RefreshAllCommand = new AsyncRelayCommand(_sources.RefreshAllAsync);
        _sources.PropertyChanged += OnSourcesChanged;
    }

    /// <summary>全部源行(电台源与搜歌源都在)。</summary>
    public ObservableCollection<MusicSourceRowViewModel> Rows => _sources.Rows;

    /// <summary>「添加音源」表单。</summary>
    public SourceAddForm Form { get; }

    /// <summary>表单展开着(原型没有表单——那里是一个输入框;产品里点「添加…」原地展开,再点或「取消」收起)。</summary>
    public bool IsAdding
    {
        get => _isAdding;
        private set => SetProperty(ref _isAdding, value);
    }

    /// <summary>清单在忙(加源 / 重拉):「重拉全部」进行中。</summary>
    public bool IsBusy => _sources.IsBusy;

    /// <summary>「添加…」:没展开就展开;已展开再点 = 收起(等同取消)。</summary>
    public ICommand AddCommand { get; }

    /// <summary>收起表单并清空。</summary>
    public ICommand CancelCommand { get; }

    /// <summary>表单里的「添加」:成了就收起;没过留给人改(原因在 <see cref="SourceAddForm.Hint" />)。</summary>
    public IAsyncRelayCommand SubmitCommand { get; }

    /// <summary>「重拉全部源」:逐个源补拉站点清单,结果落状态行。</summary>
    public IAsyncRelayCommand RefreshAllCommand { get; }

    /// <summary>进设置页(或设置页开着时界面语言切了):重读源表,没探测过的源顺手后台探一下(行上才会出「已连接 / 重拉」)。</summary>
    public void Refresh()
    {
        _sources.ReloadRows();
        _sources.ProbeUnknown(Rows.Select(r => r.Source));
        Form.Refresh();
        OnPropertyChanged(nameof(IsBusy));
    }

    /// <summary>删除源(站点随删)。要不要删由视图确认过再调这里。</summary>
    public void RemoveSource(long id) => _sources.Remove(id);

    private void ToggleAddForm()
    {
        if (IsAdding)
        {
            CancelAddForm();
        }
        else
        {
            IsAdding = true;
        }
    }

    private void CancelAddForm()
    {
        Form.Clear();
        IsAdding = false;
    }

    private async Task SubmitAsync()
    {
        if (await Form.SubmitAsync() is { Length: 0 })
        {
            IsAdding = false;
        }
    }

    private void OnSourcesChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(MusicSourceListViewModel.IsBusy))
        {
            OnPropertyChanged(nameof(IsBusy));
        }
    }

    public void Dispose() => _sources.PropertyChanged -= OnSourcesChanged;
}
