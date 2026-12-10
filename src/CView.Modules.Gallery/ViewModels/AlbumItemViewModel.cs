using Avalonia.Media;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using CView.Core.Media;
using CView.Infrastructure.Imaging;

using Lang = CView.Modules.Gallery.Localization.Language;
using Tr = CView.Shell.Localization.Tr;

namespace CView.Modules.Gallery.ViewModels;

/// <summary>相簿条目芯片:封面 + 名称 + 张数,点击打开,支持就地删除。</summary>
public partial class AlbumItemViewModel : ObservableObject
{
    private readonly Action<AlbumItemViewModel> _select;
    private readonly Action<AlbumItemViewModel> _delete;
    private TimelineSampleViewModel? _coverSample;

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

    /// <summary>芯片封面(对齐原型 .album-cover):AttachCover 后由宿主触发渲染。</summary>
    public IImage? Cover => _coverSample?.Thumbnail;

    /// <summary>挂封面样张(通知链转发,异步就绪即上屏)。</summary>
    public void AttachCover(AssetRecord? coverAsset)
    {
        if (coverAsset is null || _coverSample is not null)
        {
            return;
        }

        _coverSample = new TimelineSampleViewModel(coverAsset);
        _coverSample.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(TimelineSampleViewModel.Thumbnail))
            {
                OnPropertyChanged(nameof(Cover));
            }
        };
    }

    public void LoadCover(ThumbnailService thumbnails) => _coverSample?.LoadThumbnail(thumbnails);

    /// <summary>换库/重建芯片时释放位图。</summary>
    public void UnloadCover()
    {
        _coverSample?.Unload();
        _coverSample = null;
    }

    [RelayCommand]
    private void Select() => _select(this);

    [RelayCommand]
    private void Delete() => _delete(this);

    /// <summary>刷新张数(加片/移片后由父级调用)。</summary>
    public void UpdateCount(int count) => Count = count;

    public void Rename(string name) => Name = name;
}

/// <summary>
/// 相簿总览页一张封面卡(对齐原型 .album-card):封面 + 名称 + 张数,点击进相簿。
/// 封面与时间轴样张同款 Tiny 懒渲染管线。
/// </summary>
public sealed partial class AlbumCardViewModel : ObservableObject
{
    private readonly TimelineSampleViewModel? _coverSample;
    private readonly Action<AlbumCardViewModel> _open;

    public AlbumCardViewModel(string id, string name, int count,
        AssetRecord? coverAsset, Action<AlbumCardViewModel> open)
    {
        Id = id;
        Name = name;
        Count = count;
        _open = open;
        if (coverAsset is not null)
        {
            _coverSample = new TimelineSampleViewModel(coverAsset);
            // 缩略图异步就绪转发:Cover 依赖样张 Thumbnail,不转发则图永远空。
            _coverSample.PropertyChanged += (_, e) =>
            {
                if (e.PropertyName == nameof(TimelineSampleViewModel.Thumbnail))
                {
                    OnPropertyChanged(nameof(Cover));
                }
            };
        }
    }

    public string Id { get; }

    public string Name { get; }

    public int Count { get; }

    /// <summary>张数文案(本地化)。</summary>
    public string CountLabel => Tr.F(Lang.Main.AlbumPhotosFormat, Count);

    public IImage? Cover => _coverSample?.Thumbnail;

    /// <summary>由宿主触发封面渲染;页面关闭时 Unload 释放位图。</summary>
    public void LoadCover(ThumbnailService thumbnails)
        => _coverSample?.LoadThumbnail(thumbnails);

    public void Unload() => _coverSample?.Unload();

    [RelayCommand]
    private void Open() => _open(this);
}
