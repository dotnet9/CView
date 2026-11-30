using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Platform.Storage;
using CView.Modules.Gallery.ViewModels;
using CView.Shell.Views;

namespace CView.Modules.Gallery.Views;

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

    /// <summary>导入 .cube 3D LUT 文件。</summary>
    private async void OnImportLutClicked(object? sender, RoutedEventArgs e)
    {
        if (TopLevel.GetTopLevel(this) is not { } topLevel || DataContext is not EditorViewModel vm)
        {
            return;
        }

        var files = await topLevel.StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions
        {
            Title = "选择 .cube 3D LUT 文件",
            AllowMultiple = false,
            FileTypeFilter =
            [
                new FilePickerFileType("cube LUT") { Patterns = ["*.cube"] },
            ],
        });
        if (files.Count > 0)
        {
            vm.SetCubeLut(files[0].Path.LocalPath);
        }
    }
}
