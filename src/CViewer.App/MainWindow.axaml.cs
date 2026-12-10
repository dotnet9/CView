using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Input;
using Avalonia.Platform.Storage;
using TKCode.Arc;

using CView.Modules.Gallery.ViewModels;
using CView.Shell.ViewModels;

using Lang = CView.Modules.Gallery.Localization.Language;
using Tr = CView.Shell.Localization.Tr;

namespace CViewer.App;

/// <summary>CViewer 主窗口:壳层宿主(ArcWindow 自绘标题栏 + 菜单栏)。</summary>
public partial class MainWindow : ArcWindow
{
    public MainWindow()
    {
        InitializeComponent();
        // 菜单里要窗口/选择器的动作:VM 发事件,这里接管。
        DataContextChanged += (_, _) =>
        {
            if (DataContext is GalleryAppViewModel vm)
            {
                vm.ImportFolderRequested += async (_, _) => await ImportFolderAsync(vm);
                vm.ExitRequested += (_, _) => Close();
            }
        };
    }

    /// <summary>菜单「导入文件夹」:选目录,受支持媒体复制导入(自动查重)。</summary>
    private async Task ImportFolderAsync(GalleryAppViewModel vm)
    {
        var folders = await StorageProvider.OpenFolderPickerAsync(new FolderPickerOpenOptions
        {
            Title = Tr.R(Lang.Main.ImportFolderPickerTitle),
            AllowMultiple = false,
        });
        if (folders.Count > 0)
        {
            await vm.ImportFolderFromPickerAsync(folders[0].Path.LocalPath);
        }
    }

    /// <summary>标题栏搜索:回车走功能搜索;Shift+Enter / 右侧按钮发给 AI 助手浮窗。</summary>
    private void OnSearchKeyDown(object? sender, Avalonia.Input.KeyEventArgs e)
    {
        if (DataContext is not ShellViewModel vm)
        {
            return;
        }

        if (e.Key == Avalonia.Input.Key.Enter)
        {
            e.Handled = true;
            if (e.KeyModifiers.HasFlag(Avalonia.Input.KeyModifiers.Shift))
            {
                _ = vm.AskAiCommand.ExecuteAsync(null);
            }
            else
            {
                _ = vm.SubmitTitleSearchCommand.ExecuteAsync(null);
            }
        }
    }

    /// <summary>「问 AI」按钮:展开浮窗并把标题栏输入直接发给助手。</summary>
    private void OnAskAiClicked(object? sender, RoutedEventArgs e)
    {
        if (DataContext is ShellViewModel vm)
        {
            _ = vm.AskAiCommand.ExecuteAsync(null);
        }
    }

    /// <summary>菜单「查看」:网格/排序/月度条/密度(与图库视图菜单同一路由)。</summary>
    private async void OnMenuViewClicked(object? sender, MenuEntryClickedEventArgs e)
    {
        if (DataContext is not GalleryAppViewModel vm)
        {
            return;
        }

        switch (e.Entry.CommandParameter)
        {
            case GridMode mode:
                await vm.SetGridModeAsync(mode);
                break;
            case CView.Infrastructure.Data.PhotoSort sort:
                await vm.SetSortAsync(sort);
                break;
            case "month":
                await vm.CycleMonthAsync();
                break;
            case "density":
                await vm.CycleDensityAsync();
                break;
        }
    }
}
