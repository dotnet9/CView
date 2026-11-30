using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace CView.Modules.Gallery.ViewModels;

/// <summary>相簿条目芯片:展示名称与张数,点击打开,支持就地删除。</summary>
public partial class AlbumItemViewModel : ObservableObject
{
    private readonly Action<AlbumItemViewModel> _select;
    private readonly Action<AlbumItemViewModel> _delete;

    public AlbumItemViewModel(string id, string name, int count,
        Action<AlbumItemViewModel> select, Action<AlbumItemViewModel> delete)
    {
        Id = id;
        Name = name;
        Count = count;
        _select = select;
        _delete = delete;
    }

    public string Id { get; }

    /// <summary>当前打开的相簿(芯片高亮用)。</summary>
    [ObservableProperty]
    public partial bool IsCurrent { get; set; }

    [ObservableProperty]
    public partial string Name { get; private set; }

    [ObservableProperty]
    public partial int Count { get; private set; }

    [RelayCommand]
    private void Select() => _select(this);

    [RelayCommand]
    private void Delete() => _delete(this);

    /// <summary>刷新张数(加片/移片后由父级调用)。</summary>
    public void UpdateCount(int count) => Count = count;

    public void Rename(string name) => Name = name;
}
