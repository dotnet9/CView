using System.Collections.ObjectModel;
using System.Windows.Input;
using CView.Modules.Music.Domain.Sources;
using CView.Modules.Music.Infrastructure.Sources;
using CView.Modules.Music.ViewModels.Radio;
using CView.Modules.Music.ViewModels.Rows;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Lang = CView.Modules.Music.Localization.Language;
using Tr = CView.Shell.Localization.Tr;

namespace CView.Modules.Music.ViewModels.Settings.Cards;

/// <summary>
/// 「添加音源」表单(设置页在线音源卡里点「添加…」才展开的那块):源名 / 地址 / 类型芯片。
/// 只管表单状态与输入校验;入库、查重、拉取都交给源清单。
/// <see cref="SubmitAsync" /> 用文案回报结果:空串即成功(表单已清空),否则是原因(写进 <see cref="Hint" />,表单留着让人改)。
/// </summary>
public sealed class SourceAddForm : ObservableObject
{
    private readonly MusicSourceListViewModel _sources;
    private string _name = string.Empty;
    private string _url = string.Empty;
    private string _kind = MusicSourceKinds.M3u;
    private string _hint = string.Empty;

    public SourceAddForm(MusicSourceListViewModel sources)
    {
        _sources = sources;
        SelectKindCommand = new RelayCommand<string?>(kind =>
        {
            if (kind is not null)
            {
                Kind = kind;
            }
        });
        KindChips = [];
        RebuildKindChips();
    }

    /// <summary>类型芯片(单选):稳定键 = kind,点芯片即选中。</summary>
    public ObservableCollection<CategoryChipViewModel> KindChips { get; }

    /// <summary>源名(可空:空则取地址的主机名)。</summary>
    public string Name
    {
        get => _name;
        set => SetProperty(ref _name, value);
    }

    /// <summary>地址(在线音源:绝对的 http / https)。</summary>
    public string Url
    {
        get => _url;
        set
        {
            if (SetProperty(ref _url, value))
            {
                Hint = string.Empty; // 改了地址,上一条没过的原因作废
            }
        }
    }

    /// <summary>选中的源类型(缺省 M3U 电台清单)。</summary>
    public string Kind
    {
        get => _kind;
        set
        {
            if (SetProperty(ref _kind, value))
            {
                SyncKindChips();
            }
        }
    }

    /// <summary>上一次提交没过的原因(空 = 没问题)。</summary>
    public string Hint
    {
        get => _hint;
        set
        {
            if (SetProperty(ref _hint, value))
            {
                OnPropertyChanged(nameof(HasHint));
            }
        }
    }

    /// <summary>有没有要给人看的原因。</summary>
    public bool HasHint => Hint.Length > 0;

    /// <summary>点类型芯片(参数 = 芯片的稳定键,即 kind)。</summary>
    public ICommand SelectKindCommand { get; }

    /// <summary>
    /// 提交:地址必填且合法 → 同类型同地址不重复 → 交源清单入库并拉取。
    /// 返回空串即成功(表单清空);否则是原因,同时写进 <see cref="Hint" />。
    /// </summary>
    public async Task<string> SubmitAsync()
    {
        if (MusicSourceAddress.IsBlank(Url))
        {
            return Reject(Tr.R(Lang.Status.SourceUrlRequired));
        }

        if (!MusicSourceAddress.TryParse(Url, allowLocalFile: false, out var address))
        {
            return Reject(Tr.R(Lang.Status.SourceUrlInvalid));
        }

        var name = string.IsNullOrWhiteSpace(Name) ? address.DefaultName : Name.Trim();
        if (_sources.HasSource(Kind, address.Text))
        {
            return Reject(Tr.F(Lang.Status.SourceExistsFormat, name));
        }

        await _sources.AddConfiguredAsync(new MusicSourceConfig(name, Kind, address.Text));
        Clear();
        return string.Empty;
    }

    /// <summary>清空输入与原因(取消、或添加成功之后);类型留着上次的选择。</summary>
    public void Clear()
    {
        Name = string.Empty;
        Url = string.Empty;
        Hint = string.Empty;
    }

    /// <summary>界面语言切了:芯片显示名重建(选中态跟着回来)。</summary>
    public void Refresh() => RebuildKindChips();

    private void RebuildKindChips()
    {
        KindChips.Clear();
        foreach (var kind in MusicSourceKinds.All)
        {
            KindChips.Add(new CategoryChipViewModel(kind, MusicSourceKindText.Label(kind)) { Command = SelectKindCommand });
        }

        SyncKindChips();
    }

    private void SyncKindChips()
    {
        foreach (var chip in KindChips)
        {
            chip.IsCurrent = chip.Key == Kind;
        }
    }

    private string Reject(string reason)
    {
        Hint = reason;
        return reason;
    }
}
