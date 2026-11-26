using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Platform.Storage;
using CView.App.ViewModels;
using CView.Infrastructure.Cinema;

namespace CView.App.Views;

/// <summary>影院面板:海报墙浏览、详情侧栏与播放;详情静态文本与图片在此接线。</summary>
public partial class CinemaView : UserControl
{
    private CinemaViewModel? _vm;
    private bool _wired;

    public CinemaView()
    {
        InitializeComponent();
        DataContextChanged += (_, _) => Wire(DataContext as CinemaViewModel);
    }

    private void Wire(CinemaViewModel? vm)
    {
        _vm = vm;
        if (vm is null)
        {
            return;
        }

        if (!_wired)
        {
            _wired = true;
            vm.PropertyChanged += (_, e) =>
            {
                if (e.PropertyName == nameof(CinemaViewModel.Selected))
                {
                    ShowDetail(vm.Selected);
                }
            };
            vm.PlayRequested += (_, episode) => Play(episode);
        }

        ShowDetail(vm.Selected);
    }

    private void ShowDetail(CinemaCardViewModel? card)
    {
        if (card is null || _vm is null)
        {
            return;
        }

        DetailTitle.Text = card.IsSeries || card.Year is null ? card.Title : $"{card.Title} ({card.Year})";
        DetailMeta.Text = card.Matched ? card.MetaLine : $"{card.MetaLine} · 待刮削识别";
        DetailGenres.Text = card.GenresText ?? string.Empty;
        DetailOverview.Text = string.IsNullOrEmpty(card.Overview)
            ? "尚无简介:刮削后自动补全。"
            : card.Overview;
        PlayButton.Content = card.PlayButtonText;
        FavButton.Content = card.FavoriteText;

        DetailPoster.Source = null;
        DetailBackdrop.Source = null;
        _vm.LoadImageAsync(card.PosterPath, bitmap => DetailPoster.Source = bitmap);
        _vm.LoadImageAsync(card.BackdropPath, bitmap => DetailBackdrop.Source = bitmap);
    }

    /// <summary>播放并按原有链路落进度;窗口关闭后刷新卡片观看状态。</summary>
    private void Play(CinemaMovie episode)
    {
        if (TopLevel.GetTopLevel(this) is not Window window || _vm is null)
        {
            return;
        }

        var title = episode.IsSeries
            ? $"{episode.SeriesTitle ?? episode.Title} S{episode.Season ?? 1:E2}E{episode.Episode:00}"
            : episode.Title;
        var resume = _vm.Playback.GetResumable(episode.FilePath)?.PositionMs ?? 0;
        var session = _vm.PlayerFactory();
        var player = new PlayerViewModel(session, title, new Uri(episode.FilePath),
            resume, (position, duration) => _vm.Playback.Save(episode.FilePath, position, duration));
        var dialog = new PlayerWindow(player);
        _ = dialog.ShowDialog(window).ContinueWith(
            _ => Avalonia.Threading.Dispatcher.UIThread.Post(() => _vm?.RefreshProgress()));
    }

    private async void OnScanClicked(object? sender, RoutedEventArgs e)
    {
        if (TopLevel.GetTopLevel(this) is not { } topLevel || _vm is null)
        {
            return;
        }

        var folders = await topLevel.StorageProvider.OpenFolderPickerAsync(new FolderPickerOpenOptions
        {
            Title = "选择影片文件夹",
            AllowMultiple = false,
        });

        if (folders.Count > 0)
        {
            await _vm.ScanFolderAsync(folders[0].Path.LocalPath);
        }
    }

    private void OnPlayClicked(object? sender, RoutedEventArgs e)
    {
        if (_vm?.Selected is { } card)
        {
            _vm.PlayEpisode(card.ResumeTarget ?? card.Episodes[0]);
        }
    }

    private void OnRematchClicked(object? sender, RoutedEventArgs e) => _vm?.OpenRematchCommand.Execute(null);

    private void OnExportNfoClicked(object? sender, RoutedEventArgs e) => _vm?.ExportNfoCommand.Execute(null);

    private void OnFavClicked(object? sender, RoutedEventArgs e)
    {
        if (_vm?.Selected is { } card)
        {
            _vm.ToggleFavorite(card);
            FavButton.Content = card.FavoriteText;
        }
    }

    private void OnCloseDetailClicked(object? sender, RoutedEventArgs e) => _vm!.Selected = null;
}
