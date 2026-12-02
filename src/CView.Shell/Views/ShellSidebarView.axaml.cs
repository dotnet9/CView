using System.Globalization;
using Avalonia;
using Avalonia.Controls;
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
            default:
                await Vm.NavigateToAsync(key);
                break;
        }
    }

    private async void OnChooseLibraryClicked(object? sender, RoutedEventArgs e)
    {
        await ChooseLibraryAsync();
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
