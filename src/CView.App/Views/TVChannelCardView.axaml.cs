using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using CView.App.ViewModels;

namespace CView.App.Views;

/// <summary>频道卡:台标懒加载,单击选中、双击开播。</summary>
public partial class TVChannelCardView : UserControl
{
    public static readonly StyledProperty<object?> HostProperty =
        AvaloniaProperty.Register<TVChannelCardView, object?>(nameof(Host));

    private bool _logoRequested;

    public TVChannelCardView()
    {
        InitializeComponent();
        DetachedFromVisualTree += (_, _) => _logoRequested = false;
    }

    /// <summary>宿主(电视面板 VM),台标加载走它的内存缓存。</summary>
    public object? Host
    {
        get => GetValue(HostProperty);
        set => SetValue(HostProperty, value);
    }

    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        if (_logoRequested || Host is not TVViewModel vm || DataContext is not TVChannelItemViewModel item)
        {
            return;
        }

        _logoRequested = true;
        vm.LoadLogoFor(item);
    }

    private void OnTapped(object? sender, TappedEventArgs e)
    {
        if (DataContext is TVChannelItemViewModel item && Host is TVViewModel vm)
        {
            vm.SelectedItem = item;
            // 单击即播(面板内嵌,换台即点):IPTV 惯例;双击走同一路径幂等。
            vm.PlayCommand.Execute(null);
            e.Handled = true;
        }
    }

    private void OnDoubleTapped(object? sender, TappedEventArgs e)
    {
        if (DataContext is TVChannelItemViewModel item && Host is TVViewModel vm)
        {
            vm.SelectedItem = item;
            vm.PlayCommand.Execute(null);
        }
    }
}
