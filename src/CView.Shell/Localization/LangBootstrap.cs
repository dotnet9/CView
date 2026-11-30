using System.Globalization;
using CodeWF.Toolkit.Lang;
using CodeWF.Toolkit.Lang.Json;

namespace CView.Shell.Localization;

/// <summary>
/// i18n 引导:应用启动时注册 JSON 语言插件并设定默认 culture;
/// 语言文件随包输出到 I18n/ 目录,用户数据目录可放置覆盖文件(后续扩展)。
/// </summary>
public static class LangBootstrap
{
    private static bool _initialized;

    public static void Initialize(string? contentRoot = null)
    {
        if (_initialized)
        {
            return;
        }

        var folder = Path.Combine(contentRoot ?? AppContext.BaseDirectory, "I18n");
        Directory.CreateDirectory(folder);
        I18nManager.Instance.Register(
            new JsonLangPlugin { ResourceFolder = folder },
            CultureInfo.GetCultureInfo("zh-CN"));
        I18nManager.Instance.Culture = CultureInfo.GetCultureInfo("zh-CN");
        _initialized = true;
    }

    /// <summary>运行时切换语言(设置页语言选择器调用)。</summary>
    public static void SetCulture(string cultureName)
    {
        Initialize();
        I18nManager.Instance.Culture = CultureInfo.GetCultureInfo(cultureName);
    }
}
