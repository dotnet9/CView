using Avalonia.Controls;
using Avalonia.Interactivity;
using CView.Modules.Music.ViewModels.Player;
using CView.Modules.Music.ViewModels.Radio;
using CView.Modules.Music.ViewModels.Shell;
using CView.Modules.Music.ViewModels;
using CView.Shell.ViewModels;
using MusicLang = CView.Modules.Music.Localization.Language;
using Tr = CView.Shell.Localization.Tr;

namespace CView.Modules.Music.Views.Settings;

/// <summary>CMusic 设置页:音乐库+在线音源管理+桌面歌词(共享核心嵌底部)。</summary>
public partial class MusicSettingsView : UserControl
{
    private MusicAppViewModel? Vm => DataContext as MusicAppViewModel;

    private bool _hookedLyrics;

    /// <summary>进入设置页装载源列表并同步按钮高亮(页面随导航可见,Loaded 兜底)。</summary>
    protected override void OnLoaded(RoutedEventArgs e)
    {
        base.OnLoaded(e);
        Vm?.MusicModule?.SourceList.ReloadRows();
        if (!_hookedLyrics && Vm?.NowPlaying is { } np)
        {
            _hookedLyrics = true; // 悬浮窗里切了锁定,设置页按钮同步(M113)
            np.PropertyChanged += (_, ev) =>
            {
                if (ev.PropertyName is nameof(NowPlayingViewModel.ShowDeskLyrics)
                    or nameof(NowPlayingViewModel.DeskLyricsLocked))
                {
                    SyncLyricsButtons();
                }
            };
        }

        SyncKindButtons();
        SyncLyricsButtons();
    }

    /// <summary>桌面歌词开关(M113,对齐原型设置行):与播放条「词」同一状态源。</summary>
    private void OnDeskLyricsToggleClicked(object? sender, RoutedEventArgs e)
    {
        if (Vm?.NowPlaying is { } np)
        {
            np.ShowDeskLyrics = !np.ShowDeskLyrics;
            SyncLyricsButtons();
        }
    }

    /// <summary>桌面歌词锁定开关(M113):悬浮窗穿透后其按钮不可达,在此解锁。</summary>
    private void OnLyricsLockClicked(object? sender, RoutedEventArgs e)
    {
        if (Vm?.NowPlaying is { } np)
        {
            np.DeskLyricsLocked = !np.DeskLyricsLocked;
            SyncLyricsButtons();
        }
    }

    /// <summary>源类型芯片:单选高亮 + 记忆 kind。</summary>
    private void OnSourceKindClicked(object? sender, RoutedEventArgs e)
    {
        if (sender is Button { Tag: string kind } && Vm?.MusicModule is { } kindMusic)
        {
            kindMusic.SourceList.SettingsSourceKind = kind;
            SyncKindButtons();
        }
    }

    private void SyncKindButtons()
    {
        var kind = Vm?.MusicModule?.SourceList.SettingsSourceKind ?? "m3u";
        foreach (var (name, value) in new[] { ("KindM3u", "m3u"), ("KindRadioBrowser", "radio-browser"), ("KindGd", "gdmusic"), ("KindMusicApi", "musicapi") })
        {
            if (this.FindControl<TKCode.Arc.Button>(name) is { } btn)
            {
                btn.Variant = value == kind ? TKCode.Arc.ButtonVariant.Primary : TKCode.Arc.ButtonVariant.Ghost;
            }
        }
    }

    /// <summary>添加音源:走模块校验/查重/拉取管线,结果落状态行。</summary>
    private async void OnAddSourceClicked(object? sender, RoutedEventArgs e)
    {
        if (Vm?.MusicModule is not { } music)
        {
            return;
        }

        // 校验不过的文案由源清单自己落到状态行;通过就清空表单。
        var error = await music.SourceList.AddFromSettingsAsync(
            music.SourceList.SettingsSourceName, music.SourceList.SettingsSourceUrl, music.SourceList.SettingsSourceKind);
        if (error.Length == 0)
        {
            music.SourceList.SettingsSourceUrl = string.Empty;
            music.SourceList.SettingsSourceName = string.Empty;
        }
    }

    /// <summary>删除音源:行对象取 id,模块管线带站点清理与侧栏重建。</summary>
    private async void OnRemoveSourceClicked(object? sender, RoutedEventArgs e)
    {
        if (sender is Button { DataContext: MusicSourceRowViewModel row } && Vm?.MusicModule is { } music)
        {
            var name = row.Source.Name;
            var confirmed = await CView.Shell.Views.ConfirmWindow.ShowAsync(
                Tr.R(MusicLang.Status.RemoveSourceTitle),
                string.Format(Tr.R(MusicLang.Status.RemoveSourceConfirmFormat), name),
                this);
            if (confirmed)
            {
                music.SourceList.Remove(row.Source.Id);
            }
        }
    }

    /// <summary>桌面歌词字号三档:写播放中心即持久化,悬浮窗即时生效。</summary>
    private void OnLyricsSizeClicked(object? sender, RoutedEventArgs e)
    {
        if (sender is Button { Tag: string tag } && double.TryParse(tag, out var size) && Vm?.NowPlaying is { } np)
        {
            np.DeskLyricsFontSize = size;
            SyncLyricsButtons();
        }
    }

    private void SyncLyricsButtons()
    {
        var np = Vm?.NowPlaying;
        if (this.FindControl<TKCode.Arc.Button>("DeskLyricsToggle") is { } toggle)
        {
            var on = np?.ShowDeskLyrics == true;
            toggle.Content = Tr.R(on ? MusicLang.Settings.DeskLyricsOn : MusicLang.Settings.DeskLyricsOff);
            toggle.Variant = on ? TKCode.Arc.ButtonVariant.Primary : TKCode.Arc.ButtonVariant.Secondary;
        }

        if (this.FindControl<TKCode.Arc.Button>("LyricsLockToggle") is { } lockBtn)
        {
            var locked = np?.DeskLyricsLocked == true;
            lockBtn.Content = Tr.R(locked ? MusicLang.Settings.DeskLyricsLocked : MusicLang.Settings.DeskLyricsLock);
            lockBtn.Variant = locked ? TKCode.Arc.ButtonVariant.Primary : TKCode.Arc.ButtonVariant.Ghost;
        }

        var size = np?.DeskLyricsFontSize ?? 17;
        foreach (var (name, value) in new[] { ("LyricsSmall", 14.0), ("LyricsMedium", 17.0), ("LyricsLarge", 22.0) })
        {
            if (this.FindControl<TKCode.Arc.Button>(name) is { } btn)
            {
                btn.Variant = value == size ? TKCode.Arc.ButtonVariant.Primary : TKCode.Arc.ButtonVariant.Ghost;
            }
        }
    }

    public MusicSettingsView()
    {
        InitializeComponent();
    }

    private void OnWelcomeClicked(object? sender, RoutedEventArgs e) => Vm?.OpenWelcomeCommand.Execute(null);
}
