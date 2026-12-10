using System.Text;
using Avalonia.Controls.Primitives;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Avalonia;
using CView.Infrastructure.Data;
using CView.Infrastructure.Intelligence;
using CView.Infrastructure.Library;
using CView.Infrastructure.Platform;
using CView.Modules.Gallery.ViewModels;
using CView.Modules.Gallery.Views;
using CView.Playback.Engine;
using CView.Shell;
using CView.Shell.Views;
using CView.Shell.ViewModels;
using CView.Shell.ViewModels.Ai;
using CView.Snaps;
using SkiaSharp;

// 界面快照:无头渲染各视图为 PNG,并做布局自检——
// 越界(被窗口边缘切掉)/挤压(容器装不下)/无模板(Arc 未覆盖的控件,渲染为空白)。
// 用法:dotnet run --project tests/CView.Snaps -- [输出目录]
var outDir = args.FirstOrDefault(a => !a.StartsWith("--"))
    ?? Path.Combine(Path.GetTempPath(), "cview-snaps");
Directory.CreateDirectory(outDir);

// 注意:必须直接调 ConfigureApp(builder),不能 builder.With(ConfigureApp)——
// Avalonia 的 With(Action<AppBuilder>) 会丢掉 UseArc 在 AfterSetup 里注册的安装回调,
// 实测两者分别得到 2123 个设计令牌与 0 个令牌(控件全部裸奔)。
var appBuilder = AppBuilder.Configure<SnapsApp>()
    .UseSkia()
    .UseHeadless(new AvaloniaHeadlessPlatformOptions { UseHeadlessDrawing = false });
ShellProgram.ConfigureApp(appBuilder);
appBuilder.SetupWithoutStarting();

var exitCode = 0;
var interactionFailures = 0;
using var done = new CancellationTokenSource();
Dispatcher.UIThread.Post(async () =>
{
    try
    {
        interactionFailures = await SnapAllAsync(outDir);
    }
    catch (Exception ex)
    {
        Console.Error.WriteLine(ex);
        exitCode = 1;
    }
    finally
    {
        done.Cancel();
    }
});
Dispatcher.UIThread.MainLoop(done.Token);
if (interactionFailures > 0)
{
    Console.WriteLine($"CView.Snaps:点击自动化 {interactionFailures} 项失败");
    exitCode = 1;
}
return exitCode;

static async Task<int> SnapAllAsync(string outDir)
{
    var root = Path.Combine(Path.GetTempPath(), "cview-snaps-lib");
    if (Directory.Exists(root))
    {
        Directory.Delete(root, recursive: true);
    }

    var photoRoot = Path.Combine(root, "photos");
    var dataRoot = Path.Combine(root, "data");
    Directory.CreateDirectory(photoRoot);

    var photos = GeneratePhotos(photoRoot);
    // 造一对字节级重复(M39d 查重端到端用):与第一张同字节的副本。
    File.Copy(photos[0], Path.Combine(photoRoot, "IMG_20230312_0000_dup.jpg"), overwrite: true);

    var galleryVm = new GalleryAppViewModel(SnapsProducts.CViewer,
        new LibrarySessionFactory(dataRoot), () => VideoPlayerSession.CreateShared(),
        new SettingsStore(Path.Combine(dataRoot, "settings.cviewer.json")));
    await galleryVm.OpenLibraryAsync(photoRoot);

    // 造一批相簿/智能相簿,让芯片条有足够的条数暴露换行问题。
    foreach (var name in new[] { "旅行", "家庭", "2023 夏天", "宠物", "风景", "朋友聚会", "工作中", "孩子成长" })
    {
        galleryVm.NewAlbumName = name;
        await galleryVm.CreateAlbumAsync();
    }

    // 给「旅行」灌满成员:相簿总览页封面卡才有真实封面可看。
    galleryVm.SelectAll();
    var travelAlbum = galleryVm.Albums.First(a => a.Name == "旅行");
    await galleryVm.OpenAlbumAsync(travelAlbum.Id);
    await galleryVm.AddSelectedToAlbumAsync();
    await galleryVm.OpenAlbumAsync(null);
    galleryVm.ClearSelection();

    await galleryVm.OpenAlbumAsync(null);
    galleryVm.NewSmartAlbumName = "全部收藏";
    await galleryVm.SaveSmartAlbumCommand.ExecuteAsync(null);

    var report = new StringBuilder();
    var clippedTotal = 0;

    // 快照宿主不走 ShellProgram.UseArc().WithTheme,accent 会落 Arc 默认金;
    // 这里显式套真机品牌 accent(brand/cviewer/product.json 晨青),快照色值即真机。
    TKCode.Arc.ArcThemeManager.Current.Apply(t => t
        .Appearance(TKCode.Arc.ArcAppearance.Light)
        .Accent(Avalonia.Media.Color.Parse("#17A88F"))
        .Preset(CView.Shell.Themes.CViewThemePreset.Create("#17A88F")));
    await SnapTasks.SettleAsync();

    var galleryWindow = SnapsWindow.Create(galleryVm);
    galleryWindow.Show();
    await Task.Delay(2500);

    foreach (var (width, height) in new[] { (1360, 860), (1100, 700) })
    {
        foreach (var module in new[] { "gallery", "ai", "settings" })
        {
            await galleryVm.NavigateToAsync(module);
            await SnapTasks.SettleAsync();
            if (module == "ai")
            {
                // 快照前原地种两条示例对话(幂等),让 AI 快照覆盖助手版式。
                var ai = galleryVm.AiModule!;
                ai.Messages.Clear();
                ai.Messages.Add(AiChatItemViewModel.User("把去年的截图整理成相簿"));
                ai.Messages.Add(AiChatItemViewModel.Assistant(
                    "好的,我来处理。先按时间筛选,再建「去年截图」相簿并加入。",
                    toolLines: ["search_photos(query=截图, 去年) → 12 张", "create_album(name=去年截图) → ok"],
                    steps: 2, seconds: 4.6));
                await SnapTasks.SettleAsync();
            }

            clippedTotal += await SnapTasks.SnapAsync(galleryWindow, $"cviewer-{module}-{width}x{height}", outDir, width, height, report);
        }
    }

    await galleryVm.NavigateToAsync("gallery");
    await SnapTasks.SettleAsync();
    await galleryVm.OpenPeopleAsync();
    await SnapTasks.SettleAsync();
    clippedTotal += await SnapTasks.SnapAsync(galleryWindow, "gallery-people-1360x860", outDir, 1360, 860, report);
    galleryVm.ExitPeople();
    await galleryVm.OpenScenesAsync();
    await SnapTasks.SettleAsync();
    clippedTotal += await SnapTasks.SnapAsync(galleryWindow, "gallery-scenes-1360x860", outDir, 1360, 860, report);
    galleryVm.CloseScenes();

    // 保险库覆盖层(侧栏「保险库」入口):说明 + 备份/校验入口 + 报告。
    await galleryVm.OpenVaultAsync();
    await SnapTasks.SettleAsync();
    clippedTotal += await SnapTasks.SnapAsync(galleryWindow, "gallery-vault-1360x860", outDir, 1360, 860, report);
    galleryVm.CloseVault();

    // 相簿总览页(侧栏「相簿」入口):封面卡片网格(库里已有 8 个相簿)。
    await galleryVm.OpenAlbumsAsync();
    await SnapTasks.SettleAsync();
    clippedTotal += await SnapTasks.SnapAsync(galleryWindow, "gallery-albums-1360x860", outDir, 1360, 860, report);
    galleryVm.CloseAlbums();

    // 体检汇总页:结果卡片,点卡片进组浏览。
    await galleryVm.OpenHealthSummaryAsync();
    await SnapTasks.SettleAsync();
    clippedTotal += await SnapTasks.SnapAsync(galleryWindow, "gallery-health-1360x860", outDir, 1360, 860, report);
    galleryVm.CloseHealthSummary();

    // 回收站列表(对齐原型 issue-list):逐项恢复/永久删除;截后恢复原状。
    var trashedAsset = galleryVm.Session!.Store.GetVisibleAssets()[0].Id;
    galleryVm.Session.Store.MarkDeleted([trashedAsset]);
    await galleryVm.SetFilterAsync(null, null, trash: true);
    await SnapTasks.SettleAsync();
    clippedTotal += await SnapTasks.SnapAsync(galleryWindow, "gallery-trash-1360x860", outDir, 1360, 860, report);
    await galleryVm.RestoreOneAsync(trashedAsset);
    await galleryVm.SetFilterAsync(null, null, trash: false);

    // 深色外观各来一张主视图。
    // 注意:外观切换必须走 ArcThemeManager(ThemeSwitcher 的正路)——直接设 Application 的
    // RequestedThemeVariant 只会翻 x:ThemeDictionaries 字典,Arc 令牌不会重算,两半各亮各的。
    TKCode.Arc.ArcThemeManager.Current.Apply(t => t.Appearance(TKCode.Arc.ArcAppearance.Dark));
    await SnapTasks.SettleAsync();
    foreach (var module in new[] { "gallery" })
    {
        await galleryVm.NavigateToAsync(module);
        await SnapTasks.SettleAsync();
        clippedTotal += await SnapTasks.SnapAsync(galleryWindow, $"{module}-dark-1360x860", outDir, 1360, 860, report);
    }

    TKCode.Arc.ArcThemeManager.Current.Apply(t => t.Appearance(TKCode.Arc.ArcAppearance.Light));
    await SnapTasks.SettleAsync();

    // 设置页暗色态:本地语言模型与 MCP 卡片的暗色可读性。
    await galleryVm.NavigateToAsync("settings");
    await SnapTasks.SettleAsync();
    TKCode.Arc.ArcThemeManager.Current.Apply(t => t.Appearance(TKCode.Arc.ArcAppearance.Dark));
    await SnapTasks.SettleAsync();
    clippedTotal += await SnapTasks.SnapAsync(galleryWindow, "settings-dark-1360x860", outDir, 1360, 860, report);
    TKCode.Arc.ArcThemeManager.Current.Apply(t => t.Appearance(TKCode.Arc.ArcAppearance.Light));
    await SnapTasks.SettleAsync();

    // —— 交互自动化:图库(搜索筛选/回收站往返,走真实命令管线) ——
    var galleryFailures = 0;

    void GalleryCheck(bool ok, string name)
    {
        if (!ok)
        {
            galleryFailures++;
        }

        report.AppendLine(ok ? $"## gallery-ui: {name} ✓" : $"## gallery-ui: {name} ✗");
    }

    // 相簿总览页封面就绪(通知链 Thumbnail → Cover;「旅行」灌了全部成员)。
    await galleryVm.OpenAlbumsAsync();
    await SnapTasks.SettleAsync();
    GalleryCheck(galleryVm.AlbumCards.FirstOrDefault(c => c.Name == "旅行")?.Cover is not null,
        "相簿封面卡缩略图就绪(旅行)");
    galleryVm.CloseAlbums();

    galleryVm.Keyword = "0";
    await galleryVm.ApplyFiltersCommand.ExecuteAsync(null);
    var filtered = galleryVm.Rows.SelectMany(r => r.Cells).Count(c => c is not null);
    GalleryCheck(filtered > 0, $"关键词筛选命中 {filtered} 张");

    galleryVm.Keyword = string.Empty;
    await galleryVm.ApplyFiltersCommand.ExecuteAsync(null);
    galleryVm.SelectAll();
    var selected = galleryVm.Rows.SelectMany(r => r.Cells).Count(c => c?.IsSelected == true);
    GalleryCheck(selected == filtered, $"Ctrl+A 全选 {selected} 张");

    await galleryVm.DeleteSelectedAsync();
    GalleryCheck(galleryVm.StatusLine.Contains("回收站"), "删除进回收站");
    await galleryVm.SetFilterAsync(null, null, trash: true);
    galleryVm.SelectAll();
    await galleryVm.RestoreSelectedAsync();
    // 恢复成功后 Reload 会把状态行刷成「当前 回收站 0 张」(清空即成功信号)。
    var restored = galleryVm.StatusLine.Contains("已恢复") || galleryVm.StatusLine.Contains("回收站 0 张");
    GalleryCheck(restored, $"回收站恢复(status={galleryVm.StatusLine})");
    await galleryVm.SetFilterAsync(null, null, trash: false);

    // —— 语言切换端到端:VM 标签与导航即时重译,切回恢复 ——
    await galleryVm.ApplyLanguage("en-US");
    var navEn = galleryVm.NavItems.FirstOrDefault(i => i.Module == "gallery")?.Label;
    var sortEn = galleryVm.SortLabel;
    var filterEn = galleryVm.FilterLabel;
    GalleryCheck(navEn == "Gallery" && sortEn == "Sort: captured ↓" && filterEn == "Filter: all",
        $"语言切换 en-US(nav={navEn}, sort={sortEn}, filter={filterEn})");
    await galleryVm.ApplyLanguage("zh-CN");
    var navZh = galleryVm.NavItems.FirstOrDefault(i => i.Module == "gallery")?.Label;
    GalleryCheck(navZh == "图库" && galleryVm.SortLabel == "排序:拍摄时间 ↓",
        $"切回 zh-CN(nav={navZh}, sort={galleryVm.SortLabel})");

    // —— 查重保留建议端到端(M39d):体检 → 重复组 → 一键保留推荐 → 撤销找回 ——
    await galleryVm.RunHealthScanCommand.ExecuteAsync(null);
    var duplicateGroup = galleryVm.HealthGroups.FirstOrDefault(g => g.Kind == "duplicate");
    GalleryCheck(duplicateGroup is { KeepId: not null },
        $"体检发现重复组且带保留建议(组={duplicateGroup?.Title ?? "无"})");
    if (duplicateGroup is { KeepId: not null })
    {
        var beforeCount = galleryVm.Session!.Store.CountVisibleAssets();
        await galleryVm.OpenHealthGroupAsync(duplicateGroup);
        GalleryCheck(galleryVm.CanKeepHealthRecommended, "重复组进入浏览且可一键保留");
        await galleryVm.KeepHealthRecommendedCommand.ExecuteAsync(null);
        var afterCount = galleryVm.Session!.Store.CountVisibleAssets();
        GalleryCheck(afterCount == beforeCount - 1, $"保留推荐删冗余(副本 {beforeCount}→{afterCount})");
        GalleryCheck(galleryVm.CanUndo, "保留推荐入撤销栈");
        await galleryVm.UndoCommand.ExecuteAsync(null);
        GalleryCheck(galleryVm.Session!.Store.CountVisibleAssets() == beforeCount, "撤销找回冗余副本");
        await galleryVm.OpenHealthGroupAsync(null); // 退出体检浏览回常规视图
    }

    // —— 隐藏资产端到端(M39e):选 1 张 → 隐藏 → 已隐藏筛选找回 → 取消隐藏 → 撤销链 ——
    var firstCell = galleryVm.Rows.SelectMany(r => r.Cells).FirstOrDefault(c => c is not null);
    if (firstCell is not null)
    {
        firstCell.IsSelected = true;
        var beforeHide = galleryVm.Session!.Store.CountVisibleAssets();
        await galleryVm.HideSelectedAsync();
        GalleryCheck(galleryVm.Session!.Store.CountVisibleAssets() == beforeHide - 1,
            $"隐藏所选退出默认浏览({beforeHide}→{galleryVm.Session!.Store.CountVisibleAssets()})");

        await galleryVm.SetFilterAsync(null, null, trash: false, hidden: true);
        GalleryCheck(galleryVm.IsHiddenMode && galleryVm.Session!.Store.QueryPage(
                new CView.Infrastructure.Data.AssetQuery(0, 500, Hidden: true)).Count == 1,
            "已隐藏筛选可见隐藏张");
        // 隐藏命令清了选中;在隐藏视图里重新选中有隐藏张再取消隐藏。
        var hiddenCell = galleryVm.Rows.SelectMany(r => r.Cells).FirstOrDefault(c => c is not null);
        if (hiddenCell is not null)
        {
            hiddenCell.IsSelected = true;
        }

        await galleryVm.UnhideSelectedAsync();
        GalleryCheck(galleryVm.Session!.Store.CountVisibleAssets() == beforeHide, "取消隐藏恢复默认可见");
        await galleryVm.SetFilterAsync(null, null, trash: false);
    }

    // —— 时间轴端到端(M39f):年层 → 月层 → 日层 → 点日进入当天浏览 ——
    await galleryVm.EnterTimelineCommand.ExecuteAsync(null);
    GalleryCheck(galleryVm.IsTimelineMode && galleryVm.TimelineCards.Count == 2,
        $"时间轴年层卡片({galleryVm.TimelineCards.Count} 年)");
    var year2024 = galleryVm.TimelineCards.FirstOrDefault(c => c.Key == "2024");
    if (year2024 is not null)
    {
        await galleryVm.OpenTimelineCardAsync(year2024.TapKey);
        GalleryCheck(galleryVm.TimelineYear == "2024" && galleryVm.TimelineCards.Count >= 1,
            $"2024 年月层卡片({galleryVm.TimelineCards.Count} 月)");
        var firstMonth = galleryVm.TimelineCards.FirstOrDefault();
        if (firstMonth is not null)
        {
            await galleryVm.OpenTimelineCardAsync(firstMonth.TapKey);
            GalleryCheck(galleryVm.TimelineMonth is not null && galleryVm.TimelineCards.Count >= 1,
                $"月层日卡({galleryVm.TimelineCards.Count} 天)");
            var firstDay = galleryVm.TimelineCards.FirstOrDefault();
            if (firstDay is not null)
            {
                var dayCount = firstDay.Count;
                await galleryVm.OpenTimelineCardAsync(firstDay.TapKey);
                var dayStored = galleryVm.Session!.Store.QueryPage(
                    new CView.Infrastructure.Data.AssetQuery(0, 500, Day: firstDay.Key)).Count;
                GalleryCheck(!galleryVm.IsTimelineMode && dayStored == dayCount,
                    $"点日进入当天浏览({firstDay.Key} 库存 {dayStored} 张)");
            }
        }
    }
    await galleryVm.CloseTimelineCommand.ExecuteAsync(null);

    // —— 自然语言日期搜索(M40):「2024」转时间筛选;非日期回落关键词;清空回全量 ——
    await galleryVm.RouteSearchAsync("2024");
    var dateParsed = CView.Core.Media.SearchDateParser.TryParse("2024",
        DateTimeOffset.Now, out var range2024);
    var expected2024 = dateParsed
        ? galleryVm.Session!.Store.QueryPage(
            new CView.Infrastructure.Data.AssetQuery(0, 500,
                CapturedFrom: range2024.FromUnix, CapturedTo: range2024.ToUnix)).Count
        : 0;
    GalleryCheck(dateParsed && expected2024 > 0 && galleryVm.FilterLabel.Contains("2024"),
        $"日期搜索转时间筛选(2024 年库存 {expected2024} 张)");
    await galleryVm.RouteSearchAsync("海边拉");
    await galleryVm.RouteSearchAsync(string.Empty);
    GalleryCheck(galleryVm.Session!.Store.CountVisibleAssets() == 85, "清空搜索回全量(85)");

    var viewerFailures = 0;
    var interactionTotal = galleryFailures + viewerFailures;

    // 独立窗口:欢迎页、查看器、编辑器、MCP 写操作确认弹窗。
    var welcome = new WelcomeWindow { DataContext = galleryVm };
    welcome.Show();
    await SnapTasks.SettleAsync();
    clippedTotal += await SnapTasks.SnapAsync(welcome, "welcome-1360x860", outDir, 1360, 860, report);
    clippedTotal += await SnapTasks.SnapAsync(welcome, "welcome-980x680", outDir, 980, 680, report);
    welcome.Close();

    var viewerVm = new ViewerViewModel(galleryVm.Session!, 0);
    var viewer = new ViewerWindow(viewerVm);
    viewer.Show();
    await SnapTasks.SettleAsync();
    clippedTotal += await SnapTasks.SnapAsync(viewer, "viewer-1360x860", outDir, 1360, 860, report);

    // —— 交互自动化:查看器信息面板(ℹ 开关 / 评分与收藏就地写库) ——

    void ViewerCheck(bool ok, string name)
    {
        if (!ok)
        {
            viewerFailures++;
        }

        report.AppendLine(ok ? $"## viewer-ui: {name} ✓" : $"## viewer-ui: {name} ✗");
    }

    async Task ClickInViewer(Visual control)
    {
        var m = control.TransformToVisual(viewer) ?? Matrix.Identity;
        var c = new Point(control.Bounds.Width / 2, control.Bounds.Height / 2).Transform(m);
        viewer.MouseMove(c);
        viewer.MouseDown(c, MouseButton.Left);
        viewer.MouseUp(c, MouseButton.Left);
        await SnapTasks.SettleAsync();
    }

    var infoButton = viewer.GetVisualDescendants().OfType<TKCode.Arc.Button>()
        .FirstOrDefault(b => b.Command == viewerVm.ToggleInfoCommand && b.IsEffectivelyVisible);
    if (infoButton is not null)
    {
        await ClickInViewer(infoButton);
    }

    var infoPanel = viewer.GetVisualDescendants().OfType<Border>()
        .FirstOrDefault(b => (string?)b.Tag == "InfoPanel");
    ViewerCheck(viewerVm.IsInfoOpen && infoPanel is { IsEffectivelyVisible: true }, "信息面板 ℹ 开关展开");
    ViewerCheck(!string.IsNullOrEmpty(viewerVm.InfoDimensions) && !string.IsNullOrEmpty(viewerVm.InfoFileSize),
        "尺寸/大小信息行填充");

    var star3 = infoPanel?.GetVisualDescendants().OfType<TKCode.Arc.Button>()
        .FirstOrDefault(b => b.CommandParameter as string == "3" && b.IsEffectivelyVisible);
    if (star3 is not null)
    {
        await ClickInViewer(star3);
    }

    var stored = galleryVm.Session!.Store.QueryPage(0, 1).FirstOrDefault();
    ViewerCheck(viewerVm.Current?.Rating == 3 && stored?.Rating == 3, "评分 ★3 就地写库回读");

    viewerVm.ToggleFavoriteCommand.Execute(null);
    await SnapTasks.SettleAsync();
    var storedFavorite = galleryVm.Session!.Store.QueryPage(0, 1).FirstOrDefault();
    ViewerCheck(storedFavorite?.Favorite == true, "收藏切换写库回读");

    // 胶片条(M39b):构建数量对账 + 点击跳转 + 高亮同步。
    ViewerCheck(viewerVm.HasFilmstrip && viewerVm.Filmstrip.Count == galleryVm.Session!.Store.CountVisibleAssets(),
        $"胶片条构建对账({viewerVm.Filmstrip.Count} 项)");
    var filmItem7 = viewer.GetVisualDescendants().OfType<Border>()
        .FirstOrDefault(b => b.Classes.Contains("filmitem") && b.Tag as int? == 7 && b.IsEffectivelyVisible);
    if (filmItem7 is not null)
    {
        await ClickInViewer(filmItem7);
    }

    ViewerCheck(viewerVm.Index == 7 && viewerVm.Filmstrip.Count > 7 && viewerVm.Filmstrip[7].IsCurrent,
        "胶片条点击跳转 index=7 + 高亮同步");

    viewerVm.ToggleInfoCommand.Execute(null); // 收面板再关窗
    viewer.Close();

    galleryWindow.Hide();
    var editorVm = new EditorViewModel(photos[0]);
    var editor = new EditorWindow(editorVm);
    editor.Show();
    await SnapTasks.SettleAsync();

    // —— 交互自动化:编辑器(HSL 芯片点击/滑杆赋值/裁剪拖拽) ——
    var editorFailures = 0;

    void EditorCheck(bool ok, string name)
    {
        if (!ok)
        {
            editorFailures++;
        }

        report.AppendLine(ok ? $"## editor-ui: {name} ✓" : $"## editor-ui: {name} ✗");
    }

    var greenChip = editor.GetVisualDescendants().OfType<TKCode.Arc.Button>()
        .FirstOrDefault(b => b.Content as string == "绿" && b.IsEffectivelyVisible);
    if (greenChip is not null)
    {
        var m = greenChip.TransformToVisual(editor) ?? Avalonia.Matrix.Identity;
        var c = new Point(greenChip.Bounds.Width / 2, greenChip.Bounds.Height / 2).Transform(m);
        editor.MouseMove(c);
        editor.MouseDown(c, MouseButton.Left);
        editor.MouseUp(c, MouseButton.Left);
        await SnapTasks.SettleAsync();
    }

    EditorCheck(editorVm.HslChannelIndex == 3, $"HSL 芯片「绿」点击切通道(chip={greenChip is not null}, idx={editorVm.HslChannelIndex})");

    editorVm.HslSat = 0.4f;
    await SnapTasks.SettleAsync();
    EditorCheck(editorVm.HslLabel.Contains("绿"), $"滑杆赋值入 HSL 标签({editorVm.HslLabel})");

    // 裁剪拖拽:预览区中段按下 → 斜拖 → 松手;断言归一化矩形落位。
    var preview = editor.GetVisualDescendants().OfType<Border>()
        .FirstOrDefault(b => b.Name == "PreviewHost");
    if (preview is not null)
    {
        var m = preview.TransformToVisual(editor) ?? Avalonia.Matrix.Identity;
        var topLeft = new Point(0, 0).Transform(m);
        var size = preview.Bounds;
        var start = new Point(topLeft.X + size.Width * 0.25, topLeft.Y + size.Height * 0.25);
        var end = new Point(topLeft.X + size.Width * 0.75, topLeft.Y + size.Height * 0.75);
        editor.MouseMove(start);
        editor.MouseDown(start, MouseButton.Left);
        for (var step = 1; step <= 4; step++)
        {
            var mid = new Point(start.X + (end.X - start.X) * step / 4,
                start.Y + (end.Y - start.Y) * step / 4);
            editor.MouseMove(mid);
            await SnapTasks.SettleAsync();
        }

        editor.MouseUp(end, MouseButton.Left);
        await SnapTasks.SettleAsync();
        EditorCheck(editorVm.HasCrop
            && MathF.Abs(editorVm.CropW - 0.5f) < 0.02f
            && MathF.Abs(editorVm.CropH - 0.5f) < 0.02f,
            $"预览拖拽裁剪落位({editorVm.CropW * 100:F0}% × {editorVm.CropH * 100:F0}%)");
    }
    else
    {
        editorFailures++;
        report.AppendLine("## editor-ui: 找不到预览宿主 ✗");
    }

    interactionTotal += editorFailures;

    clippedTotal += await SnapTasks.SnapAsync(editor, "editor-crop-1100x700", outDir, 1100, 700, report);
    editor.Close();

    // MCP 写操作确认弹窗(预填示例工具与目标,验证真实文案下布局不越界)。
    var mcpConfirm = new McpConfirmationWindow();
    mcpConfirm.ToolText.Text = "工具:create_album";
    mcpConfirm.TargetText.Text = "目标:外部相簿(来自 Claude Desktop)";
    mcpConfirm.Show();
    await SnapTasks.SettleAsync();
    clippedTotal += await SnapTasks.SnapAsync(mcpConfirm, "mcp-confirm-460xauto", outDir, 460, 320, report);
    mcpConfirm.Close();

    galleryWindow.Hide();
    var boundaryFailures = RunBoundaryChecks(report);
    File.WriteAllText(Path.Combine(outDir, "report.txt"), report.ToString());
    Console.WriteLine(report.ToString());
    return interactionTotal + boundaryFailures;
}

static List<string> GeneratePhotos(string root)
{
    var files = new List<string>();
    var random = new Random(20241126);
    var dates = new[]
    {
        new DateTime(2023, 3, 12, 10, 30, 0, DateTimeKind.Utc),
        new DateTime(2023, 7, 4, 16, 5, 0, DateTimeKind.Utc),
        new DateTime(2023, 11, 20, 9, 45, 0, DateTimeKind.Utc),
        new DateTime(2024, 1, 1, 0, 10, 0, DateTimeKind.Utc),
        new DateTime(2024, 5, 18, 14, 20, 0, DateTimeKind.Utc),
        new DateTime(2024, 9, 30, 18, 0, 0, DateTimeKind.Utc),
    };

    for (var i = 0; i < 84; i++)
    {
        var date = dates[i % dates.Length].AddMinutes(i * 3);
        var folder = Path.Combine(root, date.Year.ToString(), date.Month.ToString("D2"));
        Directory.CreateDirectory(folder);
        var path = Path.Combine(folder, $"IMG_{date:yyyyMMdd}_{i:D4}.jpg");
        var portrait = i % 3 == 0;
        using var bitmap = new SKBitmap(portrait ? 900 : 1600, portrait ? 1350 : 1000);
        using var canvas = new SKCanvas(bitmap);
        using var shader = SKShader.CreateLinearGradient(
            new SKPoint(0, 0), new SKPoint(bitmap.Width, bitmap.Height),
            [new SKColor((byte)random.Next(256), (byte)random.Next(256), (byte)random.Next(256)),
             new SKColor((byte)random.Next(256), (byte)random.Next(256), (byte)random.Next(256))],
            SKShaderTileMode.Clamp);
        using var paint = new SKPaint { Shader = shader };
        canvas.DrawRect(0, 0, bitmap.Width, bitmap.Height, paint);
        using var shape = new SKPaint { Color = SKColors.White.WithAlpha(150) };
        canvas.DrawCircle(bitmap.Width * (float)random.NextDouble(), bitmap.Height * (float)random.Next(),
            120, shape);
        canvas.DrawRect(bitmap.Width * 0.2f, bitmap.Height * 0.6f, bitmap.Width * 0.4f, 30, shape);

        using var image = SKImage.FromBitmap(bitmap);
        using var data = image.Encode(SKEncodedImageFormat.Jpeg, 86);
        File.WriteAllBytes(path, data.ToArray());
        File.SetLastWriteTimeUtc(path, date);
        files.Add(path);
    }

    return files;
}

static int RunBoundaryChecks(StringBuilder report)
{
    // 能力边界 + ask_user 目录断言(复用共享层 AI 依赖,不需要模型与 Key)。
    var failures = 0;

    void Check(bool ok, string name)
    {
        if (!ok)
        {
            failures++;
        }

        report.AppendLine(ok ? $"## boundary: {name} ✓" : $"## boundary: {name} ✗");
    }

    var names = AiToolCatalog.Build().Select(t => t.Def.Name).ToList();
    Check(names.Contains("ask_user"), "ask_user 已进目录");

    var dir = Path.Combine(Path.GetTempPath(), "cview-boundary-" + Guid.NewGuid().ToString("N"));
    Directory.CreateDirectory(dir);
    var settings = new SettingsStore(Path.Combine(dir, "settings.json"));
    var aiTools = new AiTools(new MetadataStore(new GalleryDatabase(dir)), dir);

    var galleryOnly = new HashSet<AiToolModule> { AiToolModule.Gallery };
    var vm = new AiViewModel(aiTools, settings, galleryOnly);
    var narrow = vm.CandidateSpecs("deep", galleryOnly).Select(t => t.Def.Name).ToList();
    Check(narrow.Contains("ask_user") && narrow.Contains("search_photos") && !narrow.Contains("search_movies"),
        "能力边界收窄到图库+ask_user");
    Check(narrow.Count == 37, $"图库 36 + ask_user = 37(实际 {narrow.Count})");

    vm.ApplyRuntimeModules(galleryOnly);
    var prompt = vm.CurrentSystemPrompt();
    Check(prompt.Contains("已开启模块:图库"), "提示词能力边界只列已开启模块");

    settings.Save(settings.Load() with { AiRolePrompt = "你是细致的影像管家;先汇报再行动。" });
    Check(vm.CurrentSystemPrompt().StartsWith("你是细致的影像管家"), "角色提示词组装在前");

    var miss = aiTools.DispatchAsync("ask_user", "{}").GetAwaiter().GetResult();
    Check(miss.Contains("question 不能为空"), "ask_user 坏参数可读报错");
    var hitAsk = aiTools.DispatchAsync("ask_user",
        "{\"question\":\"删哪些?\",\"options\":[\"全部\",\"仅重复\"] }").GetAwaiter().GetResult();
    Check(hitAsk.Contains("删哪些?") && hitAsk.Contains("仅重复"), "ask_user 直通回执");

    Console.WriteLine($"## boundary: 能力边界/ask_user 断言完成,失败 {failures}");
    return failures;
}
