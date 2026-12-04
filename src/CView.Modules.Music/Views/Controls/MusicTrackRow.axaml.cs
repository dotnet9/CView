using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using CView.Modules.Music.ViewModels.Rows;
using CView.Modules.Music.ViewModels.Rows.Menu;
using CommunityToolkit.Mvvm.Input;
using TKCode.Arc;
using Lang = CView.Modules.Music.Localization.Language;
using Tr = CView.Shell.Localization.Tr;

namespace CView.Modules.Music.Views.Controls;

/// <summary>
/// 曲目行控件:点行即播;右键(Arc 的 ContextMenu 附件接管,菜单在指针处开)与 ⋯ 键弹同一张菜单。
/// 菜单有哪些项由行 VM 的 <see cref="MusicTrackRowViewModel.MenuItems" /> 决定,
/// 这里只负责在点了「先问一句」的项时先弹输入框,问到的文字当命令参数。
/// </summary>
public partial class MusicTrackRow : UserControl
{
    public MusicTrackRow()
    {
        InitializeComponent();
    }

    /// <summary>这一行的菜单面(没开时不在可视树里;界面自动化靠它找到菜单行)。</summary>
    public MenuSurface Menu => RowMenu;

    private void OnRowReleased(object? sender, PointerReleasedEventArgs e)
    {
        // 右键归 Arc 的 ContextMenu 附件;这里只管左键点行即播
        if (!e.Handled
            && e.GetCurrentPoint(this).Properties.PointerUpdateKind == PointerUpdateKind.LeftButtonReleased
            && DataContext is MusicTrackRowViewModel row)
        {
            row.PlayCommand.Execute(null);
        }
    }

    /// <summary>⋯ 键:菜单从键的右沿弹出(原型在点击处弹;右边放不下时 Arc 自动往左让)。</summary>
    private void OnMenuClicked(object? sender, RoutedEventArgs e)
    {
        if (sender is Control key)
        {
            RowMenu.OpenAt(key, new Point(key.Bounds.Width, key.Bounds.Height / 2), MenuOpenFocus.Surface);
        }
    }

    private async void OnMenuItemClicked(object? sender, MenuEntryClickedEventArgs e)
    {
        if (e.Entry.DataContext is not TrackMenuAction { Prompt: { } prompt, Command: { } command })
        {
            return;
        }

        var answer = await CView.Shell.Views.PromptWindow.ShowAsync(
            prompt.Placeholder, string.Empty, this,
            okText: prompt.OkText, cancelText: Tr.R(Lang.View.Cancel));
        if (string.IsNullOrWhiteSpace(answer))
        {
            return;
        }

        if (command is IAsyncRelayCommand<string?> asyncCommand)
        {
            await asyncCommand.ExecuteAsync(answer);
        }
        else
        {
            command.Execute(answer);
        }
    }
}
