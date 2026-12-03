using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Platform.Storage;
using CView.Modules.Music.ViewModels.Pages;
using Lang = CView.Modules.Music.Localization.Language;
using Tr = CView.Shell.Localization.Tr;

namespace CView.Modules.Music.Views.Pages;

/// <summary>我的歌单页:视图只管文件选择与对话框,建单/收歌都在 <see cref="MusicPlaylistViewModel" />。</summary>
public partial class MusicPlaylistsPage : UserControl
{
    public MusicPlaylistsPage()
    {
        InitializeComponent();
    }

    /// <summary>「⬆ 导入 M3U」(M108):选文件 → 解析 → 只收库内文件入新歌单。</summary>
    private async void OnImportM3U(object? sender, RoutedEventArgs e)
    {
        if (DataContext is not MusicPlaylistViewModel playlists || TopLevel.GetTopLevel(this) is not { } window)
        {
            return;
        }

        var files = await window.StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions
        {
            Title = Tr.R(Lang.View.ImportM3U),
            AllowMultiple = false,
            FileTypeFilter = [new FilePickerFileType("M3U") { Patterns = ["*.m3u", "*.m3u8"] }],
        });
        if (files.Count == 0)
        {
            return;
        }

        await using var stream = await files[0].OpenReadAsync();
        using var reader = new StreamReader(stream);
        var text = await reader.ReadToEndAsync();
        var entries = CView.Content.Iptv.M3UPlaylist.Parse(text);
        var defaultName = System.IO.Path.GetFileNameWithoutExtension(files[0].Name);
        var name = await CView.Shell.Views.PromptWindow.ShowAsync(
            Tr.R(Lang.View.ImportM3U), defaultName, this,
            okText: Tr.R(Lang.View.CreatePlaylist), cancelText: Tr.R(Lang.View.Cancel));
        if (name is null)
        {
            return;
        }

        await playlists.ImportFromM3UAsync(name, entries.Select(entry => entry.Url));
    }
}
