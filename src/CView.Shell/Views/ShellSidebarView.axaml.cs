using System.Globalization;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.VisualTree;
using Avalonia.Interactivity;
using Avalonia.Markup.Xaml;
using Avalonia.Media;
using Avalonia.Platform.Storage;
using CView.Shell.ViewModels;
using TKCode.Arc.Icons.Lucide;
using Lang = CView.Shell.Localization.Language;
using Tr = CView.Shell.Localization.Tr;

namespace CView.Shell.Views;

/// <summary>
/// 壳层侧栏(数据驱动):图库卡 + 分区导航 + 底部状态。
/// 导航结构来自 ShellViewModel.NavItems,产品外壳重写 BuildNavItems 即换侧栏。
/// </summary>
public partial class ShellSidebarView : UserControl
{
    private ShellViewModel Vm => (ShellViewModel)DataContext!;

    public ShellSidebarView()
    {
        AvaloniaXamlLoader.Load(this);
        // 产品源项(action:source:{id})右键 → 删除确认菜单。
        ContextRequested += OnSidebarContextRequested;
    }

    /// <summary>侧边导航:Tag 携带模块键;welcome/rescan 是库操作子项,单独路由。</summary>
    private async void OnNavClicked(object? sender, RoutedEventArgs e)
    {
        if (sender is not Button { Tag: string key })
        {
            return;
        }

        if (key.StartsWith("action:", StringComparison.Ordinal))
        {
            Vm.RunSidebarAction(key["action:".Length..]);
            return;
        }

        switch (key)
        {
            case "welcome":
                Vm.OpenWelcomeCommand.Execute(null);
                break;
            case "rescan":
                await Vm.RescanAsync();
                break;
            case "addlibrary":
                // 产品自定义「添加本地音乐」:选目录即开库(换库同路)。
                await ChooseLibraryAsync();
                break;
            case "addsource":
                // 产品自定义「添加在线源」:Prompt 输入源地址 → 产品钩子建源拉取(默认 m3u)。
                var url = await CView.Shell.Views.PromptWindow.ShowAsync(
                    Tr.R(Lang.Sidebar.AddOnlineSource), string.Empty, this,
                    okText: Tr.R(Lang.Sidebar.AddOnlineSource), cancelText: Tr.R(Lang.Sidebar.Cancel));
                if (url is not null)
                {
                    Vm.RunSidebarAction($"addsource:{url}");
                }

                break;
            default:
                await Vm.NavigateToAsync(key);
                break;
        }
    }

    private async void OnChooseLibraryClicked(object? sender, RoutedEventArgs e)
    {
        await ChooseLibraryAsync();
    }

    /// <summary>在线源项右键:确认后删除该源(含已拉取站点;侧栏即时重建)。</summary>
    private async void OnSidebarContextRequested(object? sender, ContextRequestedEventArgs e)
    {
        if (!e.TryGetPosition(this, out var pt))
        {
            return;
        }

        var hit = this.InputHitTest(pt) as Avalonia.Visual;
        for (var node = hit; node is not null; node = node.GetVisualParent())
        {
            if (node is Button { Tag: string tag } btn
                && tag.StartsWith("action:source:", StringComparison.Ordinal)
                && Vm is CView.Shell.ViewModels.ShellViewModel shellVm)
            {
                e.Handled = true;
                var menu = new Avalonia.Controls.ContextMenu();
                menu.Items.Add(new Avalonia.Controls.MenuItem
                {
                    Header = Lang.Sidebar.RemoveSource,
                    Command = new RelayCommandWrapper(async () =>
                    {
                        var id = long.Parse(tag["action:source:".Length..]);
                        var name = shellVm.NavItems.FirstOrDefault(n => n.Module == tag)?.Label ?? tag;
                        if (await CView.Shell.Views.ConfirmWindow.ShowAsync(
                                Lang.Sidebar.RemoveSource,
                                Tr.F(Lang.Sidebar.RemoveConfirmFormat, name),
                                this))
                        {
                            shellVm.RunSidebarAction($"removesource:{id}");
                        }
                    }),
                });
                menu.Open(btn);
                return;
            }
        }
    }

    /// <summary>最小命令包装(动态菜单项;项目无现成 DelegateCommand)。</summary>
    private sealed class RelayCommandWrapper(Action execute) : System.Windows.Input.ICommand
    {
        public event EventHandler? CanExecuteChanged { add { } remove { } }
        public bool CanExecute(object? parameter) => true;
        public void Execute(object? parameter) => execute();
    }

    /// <summary>选目录并开库(顶部卡按钮与产品「添加本地音乐」共用)。</summary>
    private async Task ChooseLibraryAsync()
    {
        // UserControl 不带 StorageProvider,从宿主 TopLevel 取(移动端也是同一入口)。
        if (TopLevel.GetTopLevel(this) is not { } topLevel)
        {
            return;
        }

        var folders = await topLevel.StorageProvider.OpenFolderPickerAsync(new FolderPickerOpenOptions
        {
            Title = Tr.R(Lang.Picker.PhotoFolder),
            AllowMultiple = false,
        });

        if (folders.Count > 0)
        {
            await Vm.OpenLibraryAsync(folders[0].Path.LocalPath);
        }
    }

    /// <summary>左下角设置按钮:等价于导航到设置页。</summary>
    private void OnSettingsClicked(object? sender, RoutedEventArgs e)
    {
        _ = Vm.NavigateToAsync("settings");
    }
}

/// <summary>Lucide 图标名 → 枚举;未知名回退 Images。</summary>
public sealed class LucideKindConverter : Avalonia.Data.Converters.IValueConverter
{
    public object? Convert(object? value, System.Type targetType, object? parameter, CultureInfo culture) =>
        value is string name
        && System.Enum.TryParse(name, ignoreCase: true, out LucideIconKind kind)
            ? kind
            : LucideIconKind.Images;

    public object? ConvertBack(object? value, System.Type targetType, object? parameter, CultureInfo culture) =>
        value?.ToString();
}

/// <summary>模式色资源键 → 画刷(应用级资源查找)。</summary>
public sealed class ResourceKeyToBrushConverter : Avalonia.Data.Converters.IValueConverter
{
    public object? Convert(object? value, System.Type targetType, object? parameter, CultureInfo culture) =>
        value is string key
        && Application.Current?.TryFindResource(key, out var resource) == true
            ? resource as IBrush
            : Brushes.Transparent;

    public object? ConvertBack(object? value, System.Type targetType, object? parameter, CultureInfo culture) =>
        throw new NotSupportedException();
}

/// <summary>子级行图标 14,模块行图标 16。</summary>
public sealed class NavIconSizeConverter : Avalonia.Data.Converters.IValueConverter
{
    public object Convert(object? value, System.Type targetType, object? parameter, CultureInfo culture) =>
        value is true ? 14d : 16d;

    public object? ConvertBack(object? value, System.Type targetType, object? parameter, CultureInfo culture) =>
        throw new NotSupportedException();
}
