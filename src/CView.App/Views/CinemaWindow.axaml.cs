using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Platform.Storage;
using CView.App.ViewModels;
using CView.Infrastructure.Cinema;
using TKCode.Arc;

namespace CView.App.Views;

/// <summary>影院窗口:扫描影片文件夹、TMDB 补全、详情与播放。</summary>
public partial class CinemaWindow : ArcWindow
{
    private readonly CinemaViewModel _vm;

    public CinemaWindow(CinemaViewModel viewModel)
    {
        InitializeComponent();
        _vm = viewModel;
        DataContext = viewModel;
        _vm.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(CinemaViewModel.Selected))
            {
                ShowDetail(_vm.Selected);
            }
        };
        _vm.PlayRequested += (_, movie) => Play(movie);
    }

    private void ShowDetail(CinemaMovie? movie)
    {
        if (movie is null)
        {
            return;
        }

        DetailTitle.Text = movie.Year is null ? movie.Title : $"{movie.Title} ({movie.Year})";
        DetailMeta.Text = movie.TmdbId is null
            ? "尚未刮削"
            : $"★{movie.Rating:0.0} · {movie.RuntimeMinutes} 分钟";
        DetailOverview.Text = movie.Overview ?? "选择影片文件夹扫描,或填入 TMDB Key 后刮削补全。";
        Poster.Source = null;
        _vm.LoadPosterAsync(movie, bitmap => Poster.Source = bitmap);
    }

    private void Play(CinemaMovie movie)
    {
        var session = _vm.PlayerFactory();
        var resume = _vm.Playback.GetResumable(movie.FilePath)?.PositionMs ?? 0;
        var player = new PlayerViewModel(session, movie.Title, new Uri(movie.FilePath),
            resume, (position, duration) => _vm.Playback.Save(movie.FilePath, position, duration));
        _ = new PlayerWindow(player).ShowDialog(this);
    }

    private async void OnScanClicked(object? sender, RoutedEventArgs e)
    {
        var folders = await StorageProvider.OpenFolderPickerAsync(new FolderPickerOpenOptions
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
        if (_vm.Selected is { } movie)
        {
            Play(movie);
        }
    }
}
