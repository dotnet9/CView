using Avalonia.Controls;
using Avalonia;
using CView.Modules.Gallery.ViewModels;
using CView.Modules.Gallery.Views;
using CView.Modules.Music.ViewModels.Pages;
using CView.Modules.Music.ViewModels.Shell;
using CView.Modules.Music.ViewModels;
using CView.Modules.Music.Views;
using CView.Modules.Video.ViewModels;
using CView.Modules.Video.Views;
using CView.Shell.ViewModels;
using CView.Shell.Views;

namespace CView.Snaps;

/// <summary>Snaps 测试窗口:侧栏 + 各产品模块面板(含模块 DataContext),不依赖产品 App 工程。</summary>
public static class SnapsWindow
{
    private static Avalonia.Controls.GridLength MakeGridLength(double v) => new(v, Avalonia.Controls.GridUnitType.Pixel);
    private static Avalonia.Controls.GridLength MakeGridLength(double v, Avalonia.Controls.GridUnitType u) => new(v, u);

    public static Window Create(ShellViewModel vm, string productName)
    {
        var window = new Window
        {
            Title = vm.Title,
            Width = 1280,
            Height = 820,
            WindowStartupLocation = WindowStartupLocation.CenterScreen,
        };

        // 卡带:用真主窗口(ArcWindow 自绘标题栏 + ProductShellView,含底部播放条/播放页覆盖层),与用户视角一致。
        // 品牌画刷挂卡带自家那份(应用级是拾光的);Arc 主题(珊瑚色 + 原型令牌)由出图处的 ProductThemeScope 套。
        if (productName == "cmusic")
        {
            var main = new global::CMusic.App.MainWindow { DataContext = vm, WindowStartupLocation = WindowStartupLocation.CenterScreen };
            main.Resources.MergedDictionaries.Add(new SnapsMusicPalette());
            return main;
        }

        var root = new Grid();
        root.ColumnDefinitions.Add(new ColumnDefinition { Width = MakeGridLength(248) });
        root.ColumnDefinitions.Add(new ColumnDefinition { Width = MakeGridLength(1, Avalonia.Controls.GridUnitType.Star) });

        var sidebar = new ShellSidebarView { DataContext = vm };
        root.Children.Add(sidebar);
        Grid.SetColumn(sidebar, 0);

        var content = new Grid();
        Grid.SetColumn(content, 1);
        root.Children.Add(content);

        // 模块面板:DataContext 绑到各自模块 VM;IsVisible 绑定 Show* 属性(与产品壳一致)。
        void AddModule(Control view, Avalonia.Data.Binding isVisibleBinding, object? moduleVm)
        {
            view.DataContext = moduleVm ?? vm;
            var panel = new Panel();
            panel.Bind(Panel.IsVisibleProperty, isVisibleBinding);
            panel.Children.Add(view);
            content.Children.Add(panel);
        }

        switch (productName.ToLowerInvariant())
        {
            case "cviewer" when vm is GalleryAppViewModel gallery:
                AddModule(new GalleryView(), new Avalonia.Data.Binding("ShowGallery") { Source = vm }, gallery);
                break;

            case "cvideo" when vm is VideoAppViewModel video:
                AddModule(new CinemaView(), new Avalonia.Data.Binding("ShowCinema") { Source = vm }, video.CinemaModule);
                AddModule(new NetworkCinemaView(), new Avalonia.Data.Binding("ShowNetworkCinema") { Source = vm }, video.NetworkCinemaModule);
                AddModule(new ResourceView(), new Avalonia.Data.Binding("ShowResource") { Source = vm }, video.ResourceModule);
                AddModule(new TVView(), new Avalonia.Data.Binding("ShowTV") { Source = vm }, video.TvModule);
                break;

            case "cmusic" when vm is MusicAppViewModel music:
                AddModule(new MusicView(), new Avalonia.Data.Binding("ShowMusic") { Source = vm }, music.MusicModule);
                break;
        }

        // 设置面板(三产品共用,DataContext = 壳)
        var settingsPanel = new Panel();
        settingsPanel.Bind(Panel.IsVisibleProperty, new Avalonia.Data.Binding("ShowSettings") { Source = vm });
        var settingsView = new SettingsCoreView { DataContext = vm };
        settingsPanel.Children.Add(settingsView);
        content.Children.Add(settingsPanel);

        window.Content = root;
        window.DataContext = vm;
        return window;
    }
}
