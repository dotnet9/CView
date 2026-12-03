using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using CView.Modules.Music.ViewModels;

namespace CView.Modules.Music.Views;

/// <summary>音乐内容区:内容顶栏 + 各页面。回车提交搜索;其余交互都在各页面与行控件里。</summary>
public partial class MusicView : UserControl
{
    public MusicView()
    {
        InitializeComponent();
    }

    /// <summary>搜索框回车:落在线搜歌页并真搜(逐字过滤由搜歌页 VM 随文本变化自己做)。</summary>
    private void OnSearchKeyDown(object? sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter && DataContext is MusicViewModel { Search: { } search })
        {
            e.Handled = true;
            _ = search.SubmitSearchCommand.ExecuteAsync(null);
        }
    }
}
