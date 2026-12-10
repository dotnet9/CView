using System.Collections.ObjectModel;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using CView.Core.Media;

using Lang = CView.Modules.Gallery.Localization.Language;
using Tr = CView.Shell.Localization.Tr;

namespace CView.Modules.Gallery.ViewModels;

/// <summary>人物页缩略脸:对齐小图与所属照片。</summary>
public sealed class FaceCropItemViewModel(string cropPath, string assetId, Action<string> openAsset)
{
    public string AssetId { get; } = assetId;

    /// <summary>人脸对齐图(112×112 落盘 PNG);缺失给空。</summary>
    public IImage? Image { get; } = File.Exists(cropPath) ? LoadSafely(cropPath) : null;

    public void Open() => openAsset(assetId);

    private static IImage? LoadSafely(string path)
    {
        try
        {
            return new Bitmap(path);
        }
        catch (Exception ex) when (ex is IOException or InvalidOperationException)
        {
            return null;
        }
    }
}

/// <summary>
/// 人物页一个分组:命名人物或未命名聚类簇。
/// 未命名簇填名字即建人物;合并流程由外壳(点 A 合并 → 点 B)驱动。
/// </summary>
public partial class PersonGroupViewModel : ObservableObject
{
    /// <summary>命名人物 ID;未命名簇为 null。</summary>
    public int? PersonId { get; }

    /// <summary>未命名簇号;命名人物为 -1。</summary>
    public long ClusterId { get; }

    public bool IsNamed => PersonId is not null;

    [ObservableProperty]
    public partial string Name { get; set; }

    /// <summary>命名输入(未命名簇显示输入框,命名人物显示纯文本)。</summary>
    [ObservableProperty]
    public partial string NameInput { get; set; } = string.Empty;

    public int Count { get; }

    /// <summary>张数文案(本地化,卡片副标题)。</summary>
    public string CountLabel => Tr.F(Lang.People.CountFormat, Count);

    public ObservableCollection<FaceCropItemViewModel> Faces { get; } = new();

    /// <summary>组封面:第一张脸(分组填充后访问)。</summary>
    public IImage? Cover => Faces.Count > 0 ? Faces[0].Image : null;

    [RelayCommand]
    private void Rename() => _rename(this);

    [RelayCommand]
    private void Merge() => _merge(this);

    [RelayCommand]
    private void Remove() => _remove(this);

    private readonly Action<PersonGroupViewModel> _rename;
    private readonly Action<PersonGroupViewModel> _merge;
    private readonly Action<PersonGroupViewModel> _remove;

    public PersonGroupViewModel(int? personId, long clusterId, string name, int count,
        Action<PersonGroupViewModel> rename, Action<PersonGroupViewModel> merge,
        Action<PersonGroupViewModel> remove)
    {
        PersonId = personId;
        ClusterId = clusterId;
        Name = name;
        Count = count;
        _rename = rename;
        _merge = merge;
        _remove = remove;
    }
}

/// <summary>
/// 场景·时段页一个场景组:标签(即关键词)+ 张数 + 代表封面(该标签首张,对齐原型 .scene 卡)。
/// 封面与时间轴样张同款 Tiny 懒渲染;页面关闭时 Unload。
/// </summary>
public sealed partial class SceneGroupViewModel : ObservableObject
{
    private readonly TimelineSampleViewModel? _coverSample;

    public SceneGroupViewModel(string tag, int count, AssetRecord? coverAsset = null)
    {
        Tag = tag;
        Count = count;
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

    public string Tag { get; }

    public int Count { get; }

    /// <summary>张数文案(本地化,卡片副标题)。</summary>
    public string CountLabel => Tr.F(Lang.Main.AlbumPhotosFormat, Count);

    public IImage? Cover => _coverSample?.Thumbnail;

    /// <summary>由宿主触发封面渲染。</summary>
    public void LoadCover(CView.Infrastructure.Imaging.ThumbnailService thumbnails)
        => _coverSample?.LoadThumbnail(thumbnails);

    public void UnloadCover() => _coverSample?.Unload();
}

/// <summary>场景·时段页一个时段:日期区间文案 + 张数与起止。</summary>
public sealed record TripGroupViewModel(string Label, int Count, long StartMs, long EndMs);
