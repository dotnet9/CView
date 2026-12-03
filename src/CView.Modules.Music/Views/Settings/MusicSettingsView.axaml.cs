using Avalonia.Controls;
using Avalonia.Interactivity;
using CView.Modules.Music.ViewModels.Radio;
using CView.Modules.Music.ViewModels.Settings;
using CView.Modules.Music.ViewModels.Shell;
using MusicLang = CView.Modules.Music.Localization.Language;
using Tr = CView.Shell.Localization.Tr;

namespace CView.Modules.Music.Views.Settings;

/// <summary>
/// 设置页:页头 / 网格 / 各卡的数据都在 <see cref="MusicSettingsViewModel" /> 与各卡 VM 上,
/// 这里只剩「在线音源」那块还没换成原型设置行的旧表单交互(下一轮迁走)和保存键。
/// </summary>
public partial class MusicSettingsView : UserControl
{
    private MusicAppViewModel? App => (DataContext as MusicSettingsViewModel)?.Shell;

    public MusicSettingsView()
    {
        InitializeComponent();
    }

    /// <summary>进设置页装载源列表并同步按钮高亮(页面随导航可见,Loaded 兜底)。</summary>
    protected override void OnLoaded(RoutedEventArgs e)
    {
        base.OnLoaded(e);
        App?.MusicModule?.SourceList.ReloadRows();
        SyncKindButtons();
    }

    /// <summary>源类型芯片:单选高亮 + 记忆 kind。</summary>
    private void OnSourceKindClicked(object? sender, RoutedEventArgs e)
    {
        if (sender is Button { Tag: string kind } && App?.MusicModule is { } music)
        {
            music.SourceList.SettingsSourceKind = kind;
            SyncKindButtons();
        }
    }

    private void SyncKindButtons()
    {
        var kind = App?.MusicModule?.SourceList.SettingsSourceKind ?? "m3u";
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
        if (App?.MusicModule is not { } music)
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
        if (sender is Button { DataContext: MusicSourceRowViewModel row } && App?.MusicModule is { } music)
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

    /// <summary>保存 AI 助理 / 本地语言模型 / MCP 的设置(共享层那条保存)。</summary>
    private void OnSaveClicked(object? sender, RoutedEventArgs e) => App?.SaveAppSettings();
}
