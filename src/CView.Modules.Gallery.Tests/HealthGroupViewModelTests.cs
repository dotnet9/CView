using CView.Modules.Gallery.ViewModels;

using Xunit;

namespace CView.Modules.Gallery.Tests;

/// <summary>体检结论芯片:Display = 标题 + 删除后存活数重译;选中命令回传自身。</summary>
public sealed class HealthGroupViewModelTests
{
    [Fact]
    public void Display_InitiallyShowsTitle()
    {
        var group = new HealthGroupViewModel("duplicate", "重复文件(4)", ["a", "b", "c", "d"], _ => { });
        Assert.Equal("重复文件(4)", group.Display);
    }

    [Fact]
    public void UpdateLive_AfterDeletion_RewritesDisplay()
    {
        var group = new HealthGroupViewModel("duplicate", "重复文件(4)", ["a", "b", "c", "d"], _ => { });
        group.UpdateLive(2);

        Assert.Equal(2, group.LiveCount);
        // 本地化资源在单测进程未装载(Tr.R 回退原键),断言结构行为:存活数与总张数不一致时 Display 必须重算。
        Assert.NotEqual("重复文件(4)", group.Display);
    }

    [Fact]
    public void SelectCommand_ReportsSelf()
    {
        HealthGroupViewModel? selected = null;
        var group = new HealthGroupViewModel("blur", "模糊照片(1)", ["x"], g => selected = g);

        group.SelectCommand.Execute(null);

        Assert.Same(group, selected);
    }
}
