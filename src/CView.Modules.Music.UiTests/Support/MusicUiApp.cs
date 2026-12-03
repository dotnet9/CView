using Avalonia.Controls;
using Avalonia;

namespace CView.Modules.Music.UiTests.Support;

/// <summary>测试宿主 Application:没有 App.axaml,只挂画刷字典。</summary>
public sealed class MusicUiApp : Avalonia.Application
{
    public override void Initialize()
    {
        Resources.MergedDictionaries.Add(new UiPalette());
    }
}
