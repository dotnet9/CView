using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Platform.Storage;
using CView.App.ViewModels;
using CView.Infrastructure.Cinema;

namespace CView.App.Views;

/// <summary>影院面板:扫描影片文件夹、TMDB 补全、详情与播放。</summary>
public partial class CinemaView : UserControl
{
    public CinemaView()
    {
        InitializeComponent();
        DataContextChanged += (_, _) => ShowDetail(DataContext as CinemaViewModel);
    }

    private void ShowDetail(CinemaViewModel? vm)
    {
        if (vm is null)
        {
            return;
        }

        vm.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(CinemaViewModel.Selected))
            {
                ShowMovie(vm.Selected);
            }
        };
        ShowMovie(vm.Selected);
    }

    private void ShowMovie(CinemaMovie? movie)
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
        (DataContext as CinemaViewModel)?.LoadPosterAsync(movie, bitmap => Poster.Source = bitmap);
    }

    private void Play(CinemaMovie movie)
    {
        if (TopLevel.GetTopLevel(this) is not Window window || DataContext is not CinemaViewModel vm)
        {
            return;
        }

        var session = vm.PlayerFactory();
        var resume = vm.Playback.GetResumable(movie.FilePath)?.PositionMs ?? 0;
        var player = new PlayerViewModel(session, movie.Title, new Uri(movie.FilePath),
            resume, (position, duration) => vm.Playback.Save(movie.FilePath, position, duration));
        _ = new PlayerWindow(player).ShowDialog(window);
    }

    private async void OnScanClicked(object? sender, RoutedEventArgs e)
    {
        if (TopLevel.GetTopLevel(this) is not { } topLevel || DataContext is not CinemaViewModel vm)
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
            await vm.ScanFolderAsync(folders[0].Path.LocalPath);
        }
    }

    private void OnPlayClicked(object? sender, RoutedEventArgs e)
    {
        if (DataContext is CinemaViewModel { Selected: { } movie })
        {
            Play(movie);
        }
    }
}
