using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using CView.Modules.Music.ViewModels.Shell;

namespace CView.Modules.Music.Views.Shell;

/// <summary>
/// 标题栏居中搜索簇的交互:点击输入框(内层 TextBox 会把按下标成 handled,这里以 handledEventsToo 接)
/// 开联想层,Enter 提交、Esc 收起,点簇外收起;点最近词 = 填入并按档提交,点联想结果 = 直接播放 / 开播。
/// </summary>
public partial class MusicTitleSearchView : UserControl
{
    public MusicTitleSearchView()
    {
        InitializeComponent();
    }

    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        QueryInput.AddHandler(InputElement.PointerPressedEvent, OnQueryPointerPressed,
            RoutingStrategies.Bubble, handledEventsToo: true); // 内层 TextBox 吃掉按下事件也要能弹层
        if (TopLevel.GetTopLevel(this) is { } top)
        {
            top.PointerPressed += OnTopLevelPointerPressed; // 点簇外收起弹层(与原型点外部一致)
        }
    }

    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        QueryInput.RemoveHandler(InputElement.PointerPressedEvent, OnQueryPointerPressed);
        if (TopLevel.GetTopLevel(this) is { } top)
        {
            top.PointerPressed -= OnTopLevelPointerPressed;
        }

        base.OnDetachedFromVisualTree(e);
    }

    private void OnQueryPointerPressed(object? sender, PointerPressedEventArgs e)
    {
        (DataContext as TitleSearchViewModel)?.OpenPopup();
    }

    private void OnQueryKeyDown(object? sender, KeyEventArgs e)
    {
        if (DataContext is not TitleSearchViewModel vm)
        {
            return;
        }

        if (e.Key == Key.Enter)
        {
            e.Handled = true;
            _ = vm.SubmitCommand.ExecuteAsync(null);
        }
        else if (e.Key == Key.Escape && vm.PopupOpen)
        {
            e.Handled = true;
            vm.ClosePopup();
        }
    }

    private void OnTopLevelPointerPressed(object? sender, PointerPressedEventArgs e)
    {
        if (DataContext is TitleSearchViewModel { PopupOpen: true } vm && !Root.IsPointerOver)
        {
            vm.ClosePopup();
        }
    }
}
