using CView.Infrastructure.Platform;
using CView.Modules.Music.ViewModels.Settings.Cards;
using CView.Shell.Theming;
using Xunit;
using Lang = CView.Modules.Music.Localization.Language;
using ShellLang = CView.Shell.Localization.Language;
using Tr = CView.Shell.Localization.Tr;

namespace CView.Modules.Music.Tests.ViewModels.Settings.Cards;

/// <summary>设置页「外观」卡:主题与标题栏月亮钮同一偏好,语言切换交给外壳。</summary>
public sealed class AppearanceCardTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), $"cmusic-appearance-card-{Guid.NewGuid():N}");
    private readonly SettingsStore _settings;
    private readonly AppearancePreference _appearance;

    public AppearanceCardTests()
    {
        Directory.CreateDirectory(_dir);
        _settings = new SettingsStore(Path.Combine(_dir, "settings.json"));
        _appearance = new AppearancePreference(_settings, ShellAppearance.Dark, apply: _ => { });
        _appearance.Initialize();
    }

    [Fact]
    public void ThemeKey_ShowsDark_AndCyclesToLight_AndSaves()
    {
        var card = new AppearanceCard(_appearance, () => AppearanceCard.Chinese, _ => { });
        Assert.Equal(Tr.R(Lang.Settings.ThemeDark), card.Theme.Label);

        card.Theme.CycleCommand.Execute(null);

        Assert.Equal(ShellAppearance.Light, _appearance.Value);
        Assert.Equal("light", _settings.Load().Appearance);
        Assert.Equal(Tr.R(Lang.Settings.ThemeLight), card.Theme.Label);
    }

    [Fact]
    public void ThemeKey_FollowsAChangeMadeByTheTitleBarButton()
    {
        var card = new AppearanceCard(_appearance, () => AppearanceCard.Chinese, _ => { });

        _appearance.Set(ShellAppearance.Light); // 标题栏月亮钮走的就是这条路

        Assert.Equal(Tr.R(Lang.Settings.ThemeLight), card.Theme.Label);
    }

    [Fact]
    public void AfterDispose_TheThemeKeyNoLongerListens()
    {
        var card = new AppearanceCard(_appearance, () => AppearanceCard.Chinese, _ => { });
        var raised = 0;
        ((System.ComponentModel.INotifyPropertyChanged)card.Theme).PropertyChanged += (_, _) => raised++;

        card.Dispose();
        _appearance.Set(ShellAppearance.Light);

        Assert.Equal(0, raised);
    }

    [Fact]
    public void LanguageKey_CyclesAndHandsTheNewLanguageToTheShell()
    {
        var current = AppearanceCard.Chinese;
        var applied = new List<string>();
        var card = new AppearanceCard(_appearance, () => current, language =>
        {
            current = language;
            applied.Add(language);
        });
        Assert.Equal(Tr.R(ShellLang.Settings.LangZh), card.Language.Label);

        card.Language.CycleCommand.Execute(null);
        card.Language.CycleCommand.Execute(null);

        Assert.Equal([AppearanceCard.English, AppearanceCard.Chinese], applied);
        Assert.Equal(Tr.R(ShellLang.Settings.LangZh), card.Language.Label);
    }

    public void Dispose()
    {
        try
        {
            Directory.Delete(_dir, recursive: true);
        }
        catch (IOException)
        {
        }
    }
}
