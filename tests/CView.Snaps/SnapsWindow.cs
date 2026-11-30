using Avalonia;
using Avalonia.Controls;
using Avalonia.Markup.Xaml;
using CView.Modules.Gallery.ViewModels;
using CView.Modules.Gallery.Views;
using CView.Modules.Music.ViewModels;
using CView.Modules.Music.Views;
using CView.Modules.Video.ViewModels;
using CView.Modules.Video.Views;
using CView.Shell.ViewModels;
using CView.Shell.Views;

namespace CView.Snaps;

/// <summary>Snaps 测试窗口:直接在窗口内容区放侧栏+模块视图,不依赖产品 App 工程。</summary>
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

        var root = new Grid();
        root.ColumnDefinitions.Add(new ColumnDefinition { Width = MakeGridLength(248) });
        root.ColumnDefinitions.Add(new ColumnDefinition { Width = MakeGridLength(1, Avalonia.Controls.GridUnitType.Star) });

        var sidebar = new ShellSidebarView { DataContext = vm };
        root.Children.Add(sidebar);
        Grid.SetColumn(sidebar, 0);

        var content = new Grid();
        Grid.SetColumn(content, 1);
        root.Children.Add(content);

        var productNameLower = productName.ToLowerInvariant();

        void AddView(Control view, string moduleKey)
        {
            var panel = new Panel { IsVisible = vm.IsModuleEnabled(moduleKey) && vm.CurrentModule == moduleKey };
            view.DataContext = vm;
            panel.Children.Add(view);
            content.Children.Add(panel);
        }

        switch (productNameLower)
        {
            case "cviewer":
                AddView(new GalleryView(), "gallery");
                break;
            case "cvideo":
                AddView(new CinemaView(), "cinema");
                AddView(new NetworkCinemaView(), "netcinema");
                AddView(new ResourceView(), "resources");
                AddView(new TVView(), "tv");
                break;
            case "cmusic":
                AddView(new MusicView(), "music");
                break;
        }

        // 设置面板(三产品共用)
        var settingsPanel = new Panel { IsVisible = vm.CurrentModule == "settings" };
        content.Children.Add(settingsPanel);

        window.Content = root;
        window.DataContext = vm;
        return window;
    }
}
