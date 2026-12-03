using CView.Shell.Theming;
using Lang = CView.Modules.Music.Localization.Language;
using ShellLang = CView.Shell.Localization.Language;
using Tr = CView.Shell.Localization.Tr;

namespace CView.Modules.Music.ViewModels.Settings.Cards;

/// <summary>
/// 设置页「外观」卡:主题与语言两颗单键循环键。主题与标题栏月亮钮同一个偏好(<see cref="AppearancePreference" />),
/// 别处切过了键面跟着变;语言切换交给外壳(即时生效并落盘)。
/// </summary>
public sealed class AppearanceCard : IDisposable
{
    /// <summary>界面语言的两个取值(与外壳设置文件里的取值一致)。</summary>
    public const string Chinese = "zh-CN";

    public const string English = "en-US";

    private readonly AppearancePreference _appearance;

    public AppearanceCard(AppearancePreference appearance, Func<string> currentLanguage, Action<string> applyLanguage)
    {
        _appearance = appearance;
        Theme = new CyclingOption<string>(
            [ShellAppearance.Dark, ShellAppearance.Light],
            theme => Tr.R(theme == ShellAppearance.Dark ? Lang.Settings.ThemeDark : Lang.Settings.ThemeLight),
            () => appearance.IsDark ? ShellAppearance.Dark : ShellAppearance.Light,
            appearance.Set);
        Language = new CyclingOption<string>(
            [Chinese, English],
            language => Tr.R(language == Chinese ? ShellLang.Settings.LangZh : ShellLang.Settings.LangEn),
            currentLanguage,
            applyLanguage);
        _appearance.Changed += OnAppearanceChanged;
    }

    /// <summary>主题键(深色 ⇄ 浅色)。</summary>
    public CyclingOption<string> Theme { get; }

    /// <summary>语言键(中文 ⇄ English)。</summary>
    public CyclingOption<string> Language { get; }

    /// <summary>进设置页时重读键面(主题可能在标题栏切过)。</summary>
    public void Refresh()
    {
        Theme.Refresh();
        Language.Refresh();
    }

    private void OnAppearanceChanged(object? sender, EventArgs e) => Theme.Refresh();

    public void Dispose() => _appearance.Changed -= OnAppearanceChanged;
}
