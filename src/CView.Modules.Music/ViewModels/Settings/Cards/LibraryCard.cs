using System.ComponentModel;
using System.Windows.Input;
using CommunityToolkit.Mvvm.Input;
using CView.Modules.Music.ViewModels.Pages;
using CommunityToolkit.Mvvm.ComponentModel;

namespace CView.Modules.Music.ViewModels.Settings.Cards;

/// <summary>
/// 设置页「音乐库」卡:扫描摘要(「路径 · N 首 · 占用」)与重新扫描,数据取自曲库页同一份统计。
/// 重扫在曲库页的 VM 上跑(开库首扫 / 目录监听自动重扫是同一条管线);扫完统计变了,摘要跟着刷新。
/// </summary>
public sealed class LibraryCard : ObservableObject, IDisposable
{
    private readonly MusicLibraryStats _stats;
    private readonly string _musicFolder;
    private readonly MusicLibraryViewModel _library;
    private readonly Action? _goRescan;

    public LibraryCard(MusicLibraryStats stats, string musicFolder, MusicLibraryViewModel library, Action? goRescan = null)
    {
        _stats = stats;
        _musicFolder = musicFolder;
        _library = library;
        _goRescan = goRescan;
        _library.PropertyChanged += OnLibraryChanged;
        GoRescanCommand = new RelayCommand(() => _goRescan?.Invoke());
    }

    /// <summary>「本地音乐扫描」说明行:「路径 · N 首 · 占用」。</summary>
    public string ScanSummary => _stats.Summary(_musicFolder);

    /// <summary>「去扫描」:扫描入口只留在本地曲库页(与原型一致),设置页只留摘要与目录管理。</summary>
    public ICommand GoRescanCommand { get; private set; }

    /// <summary>正在扫描(扫描中「重新扫描」键不可点)。</summary>
    public bool IsBusy => _library.IsBusy;

    /// <summary>进设置页时重取统计。</summary>
    public void Refresh()
    {
        _stats.Refresh();
        OnPropertyChanged(nameof(ScanSummary));
        OnPropertyChanged(nameof(IsBusy));
    }

    // 重扫结束(IsBusy 落回)统计可能变了:重取。
    private void OnLibraryChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(MusicLibraryViewModel.IsBusy))
        {
            Refresh();
        }
    }

    public void Dispose() => _library.PropertyChanged -= OnLibraryChanged;
}
