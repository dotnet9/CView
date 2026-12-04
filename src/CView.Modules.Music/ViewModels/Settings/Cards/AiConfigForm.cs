using CommunityToolkit.Mvvm.ComponentModel;
using CView.Shell.ViewModels;

namespace CView.Modules.Music.ViewModels.Settings.Cards;

/// <summary>
/// 「接口配置」表单(设置页 AI 助理卡里点「配置…」才展开的那块):接口地址 / API Key / 模型名 / 角色提示词。
/// 打开时从外壳的现行设置抄一份草稿,<see cref="Save" /> 才写回并落盘,取消即丢——
/// 半截输入不会留在真正生效的设置里。
/// </summary>
public sealed class AiConfigForm : ObservableObject
{
    private string _baseUrl = string.Empty;
    private string _apiKey = string.Empty;
    private string _model = string.Empty;
    private string _rolePrompt = string.Empty;

    /// <summary>OpenAI 兼容接口地址。</summary>
    public string BaseUrl
    {
        get => _baseUrl;
        set => SetProperty(ref _baseUrl, value);
    }

    /// <summary>API Key(本地服务可空)。</summary>
    public string ApiKey
    {
        get => _apiKey;
        set => SetProperty(ref _apiKey, value);
    }

    /// <summary>模型名。</summary>
    public string Model
    {
        get => _model;
        set => SetProperty(ref _model, value);
    }

    /// <summary>角色提示词(空 = 默认;上限 800 字,由外壳那条保存截断)。</summary>
    public string RolePrompt
    {
        get => _rolePrompt;
        set => SetProperty(ref _rolePrompt, value);
    }

    /// <summary>打开表单:从外壳的现行设置抄一份。</summary>
    public void Load(ShellViewModel shell)
    {
        BaseUrl = shell.AiBaseUrl;
        ApiKey = shell.AiApiKey;
        Model = shell.AiModel;
        RolePrompt = shell.AiRolePrompt;
    }

    /// <summary>保存:写回外壳并落盘(去首尾空白)。</summary>
    public void Save(ShellViewModel shell)
    {
        shell.AiBaseUrl = BaseUrl.Trim();
        shell.AiApiKey = ApiKey.Trim();
        shell.AiModel = Model.Trim();
        shell.AiRolePrompt = RolePrompt;
        shell.SaveAppSettings();
    }

    /// <summary>清空草稿(取消之后;Key 这类敏感字符不留在内存的表单里)。</summary>
    public void Clear()
    {
        BaseUrl = string.Empty;
        ApiKey = string.Empty;
        Model = string.Empty;
        RolePrompt = string.Empty;
    }
}
