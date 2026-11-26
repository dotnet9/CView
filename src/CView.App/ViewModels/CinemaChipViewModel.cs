using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace CView.App.ViewModels;

/// <summary>影院筛选芯片:分类导航与类型过滤共用,选中态由面板维护。</summary>
public partial class CinemaChipViewModel : ObservableObject
{
    private readonly Action<CinemaChipViewModel> _onSelect;

    public CinemaChipViewModel(string name, bool selected, Action<CinemaChipViewModel> onSelect)
    {
        Name = name;
        _onSelect = onSelect;
        IsSelected = selected;
    }

    public string Name { get; }

    [ObservableProperty]
    public partial bool IsSelected { get; set; }

    public void SetSelected(bool selected)
    {
        IsSelected = selected;
        OnPropertyChanged(nameof(IsSelected));
    }

    [RelayCommand]
    private void Select() => _onSelect(this);
}
