using Avalonia.Controls;
using Avalonia.Input;
using CView.App.ViewModels;

namespace CView.App.Views;

/// <summary>照片编辑窗口:基调滑杆 + 曲线档位,预览即时重渲;Esc 关闭。</summary>
public partial class EditorWindow : Window
{
    public EditorWindow(EditorViewModel viewModel)
    {
        InitializeComponent();
        DataContext = viewModel;
        viewModel.RequestClose += (_, _) => Close();
        Closed += (_, _) => viewModel.DisposePreview();
        KeyDown += (_, e) =>
        {
            if (e.Key == Key.Escape)
            {
                Close();
            }
        };
    }
}
