using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using CView.Infrastructure.Data;

namespace CView.Modules.Gallery.ViewModels;

/// <summary>智能相簿芯片:点击应用规则,支持就地删除。</summary>
public partial class SmartAlbumItemViewModel : ObservableObject
{
    private readonly SmartAlbum _rule;
    private readonly Action<SmartAlbumItemViewModel> _apply;
    private readonly Action<SmartAlbumItemViewModel> _delete;

    public SmartAlbumItemViewModel(SmartAlbum rule,
        Action<SmartAlbumItemViewModel> apply, Action<SmartAlbumItemViewModel> delete)
    {
        _rule = rule;
        _apply = apply;
        _delete = delete;
        Name = rule.Name;
    }

    public SmartAlbum Rule { get; }

    /// <summary>当前应用的智能相簿(芯片高亮用)。</summary>
    [ObservableProperty]
    public partial bool IsCurrent { get; set; }

    [ObservableProperty]
    public partial string Name { get; private set; }

    [RelayCommand]
    private void Apply() => _apply(this);

    [RelayCommand]
    private void Delete() => _delete(this);
}
