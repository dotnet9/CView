# -*- coding: utf-8 -*-
"""批次3:Gallery 视图层文案 → codewf:I18n / Tr(逐条替换计数校验)"""
import io, sys
sys.stdout.reconfigure(encoding="utf-8", errors="replace")

P = "Localization.CView_Gallery."
NS = '{codewf:I18n ' + P

def patch(path, pairs, ensure_ns=False):
    t = io.open(path, encoding="utf-8-sig", newline="").read()
    nl = "\r\n" if "\r\n" in t else "\n"
    for old, new, want in pairs:
        n = t.count(old)
        if n != want:
            print(f"✗ {path}: 「{old[:60]}」 期望 {want} 处,实际 {n} 处")
            sys.exit(1)
        t = t.replace(old, new)
    if ensure_ns and 'xmlns:codewf="https://codewf.com"' not in t:
        if 'xmlns:arc=' in t:
            t = t.replace('xmlns:arc="https://github.com/AIDotNet/TKCode.Arc"',
                          'xmlns:arc="https://github.com/AIDotNet/TKCode.Arc"' + nl + '             xmlns:codewf="https://codewf.com"', 1)
    io.open(path, "w", encoding="utf-8", newline="").write(t)
    print(f"✓ {path} ({len(pairs)} 组)")

# ---------- GalleryView.axaml ----------
gv = [
    ('xmlns:data="using:CView.Infrastructure.Data"', 'xmlns:data="using:CView.Infrastructure.Data"\n               xmlns:codewf="https://codewf.com"', 1),
    ('Placeholder="搜索文件名 / 关键词"', f'Placeholder={NS}Main.SearchPlaceholder}}', 1),
    ('Header="拍摄时间 ↓"', f'Header={NS}Main.SortCapturedDesc}}', 1),
    ('Header="拍摄时间 ↑"', f'Header={NS}Main.SortCapturedAsc}}', 1),
    ('Header="名称 A-Z"', f'Header={NS}Main.SortTitleAsc}}', 1),
    ('Header="名称 Z-A"', f'Header={NS}Main.SortTitleDesc}}', 1),
    ('Header="体积 大→小"', f'Header={NS}Main.SortSizeDesc}}', 1),
    ('Header="体积 小→大"', f'Header={NS}Main.SortSizeAsc}}', 1),
    ('Header="类型(图片在前)"', f'Header={NS}Main.SortKindAsc}}', 1),
    ('<arc:MenuEntry Header="全部" CommandParameter="all" />', f'<arc:MenuEntry Header={NS}Main.FilterAll}}" CommandParameter="all" />', 1),
    ('<arc:MenuEntry Header="照片" CommandParameter="image" />', f'<arc:MenuEntry Header={NS}Main.FilterImages}}" CommandParameter="image" />', 1),
    ('<arc:MenuEntry Header="视频" CommandParameter="video" />', f'<arc:MenuEntry Header={NS}Main.FilterVideos}}" CommandParameter="video" />', 1),
    ('<arc:MenuEntry Header="收藏" CommandParameter="favorite" />', f'<arc:MenuEntry Header={NS}Main.FilterFavorites}}" CommandParameter="favorite" />', 1),
    ('<arc:MenuEntry Header="回收站" CommandParameter="trash" />', f'<arc:MenuEntry Header={NS}Main.FilterTrash}}" CommandParameter="trash" />', 1),
    ('Header="评分 ★3 以上"', f'Header={NS}Main.FilterRating3}}', 1),
    ('Header="评分 ★4 以上"', f'Header={NS}Main.FilterRating4}}', 1),
    ('Header="带旗标"', f'Header={NS}Main.FilterFlagged}}', 1),
    ('<arc:MenuEntry Header="色标 · 红" CommandParameter="label-red" />', f'<arc:MenuEntry Header={NS}Main.FilterColorRed}}" CommandParameter="label-red" />', 1),
    ('<arc:MenuEntry Header="色标 · 橙" CommandParameter="label-orange" />', f'<arc:MenuEntry Header={NS}Main.FilterColorOrange}}" CommandParameter="label-orange" />', 1),
    ('<arc:MenuEntry Header="色标 · 绿" CommandParameter="label-green" />', f'<arc:MenuEntry Header={NS}Main.FilterColorGreen}}" CommandParameter="label-green" />', 1),
    ('<arc:MenuEntry Header="色标 · 蓝" CommandParameter="label-blue" />', f'<arc:MenuEntry Header={NS}Main.FilterColorBlue}}" CommandParameter="label-blue" />', 1),
    ('<arc:MenuEntry Header="方形" CommandParameter="{x:Static vm:GridMode.Square}" />', f'<arc:MenuEntry Header={NS}Main.GridSquare}}" CommandParameter="{{x:Static vm:GridMode.Square}}" />', 1),
    ('<arc:MenuEntry Header="比例" CommandParameter="{x:Static vm:GridMode.Aspect}" />', f'<arc:MenuEntry Header={NS}Main.GridAspect}}" CommandParameter="{{x:Static vm:GridMode.Aspect}}" />', 1),
    ('<arc:MenuEntry Header="瀑布流" CommandParameter="{x:Static vm:GridMode.Waterfall}" />', f'<arc:MenuEntry Header={NS}Main.GridWaterfall}}" CommandParameter="{{x:Static vm:GridMode.Waterfall}}" />', 1),
    ('<arc:MenuEntry Header="列表" CommandParameter="{x:Static vm:GridMode.List}" />', f'<arc:MenuEntry Header={NS}Main.GridList}}" CommandParameter="{{x:Static vm:GridMode.List}}" />', 1),
    ('<arc:Button Content="人物" Variant="Secondary" Size="Small"', f'<arc:Button Content={NS}Main.PeopleChip}}" Variant="Secondary" Size="Small"', 1),
    ('<arc:Button Content="场景" Variant="Secondary" Size="Small"', f'<arc:Button Content={NS}Main.SceneChip}}" Variant="Secondary" Size="Small"', 1),
    ('<TextBlock Text="相簿" FontWeight="SemiBold"', f'<TextBlock Text={NS}Main.AlbumsLabel}}" FontWeight="SemiBold"', 1),
    ('<arc:Button Content="全部" Variant="Ghost" Size="Small" Click="OnOpenAllAlbumsClicked" />', f'<arc:Button Content={NS}Main.AlbumAll}}" Variant="Ghost" Size="Small" Click="OnOpenAllAlbumsClicked" />', 1),
    ('arc:Tooltip.Tip="智能相簿"', f'arc:Tooltip.Tip={NS}Main.SmartAlbumTip}}', 1),
    ('<arc:DropdownMenu Label="管理" Side="Bottom">', f'<arc:DropdownMenu Label={NS}Main.Manage}}" Side="Bottom">', 1),
    ('Header="新建相簿…"', f'Header={NS}Main.AlbumNew}}', 1),
    ('<arc:MenuEntry Header="加入选中" Command="{Binding AddSelectedToAlbumCommand}" />', f'<arc:MenuEntry Header={NS}Main.AlbumAddSelected}}" Command="{{Binding AddSelectedToAlbumCommand}}" />', 1),
    ('<arc:MenuEntry Header="移出选中" Command="{Binding RemoveSelectedFromAlbumCommand}" />', f'<arc:MenuEntry Header={NS}Main.AlbumRemoveSelected}}" Command="{{Binding RemoveSelectedFromAlbumCommand}}" />', 1),
    ('<arc:MenuEntry Header="删除当前相簿" Command="{Binding DeleteSelectedAlbumCommand}" />', f'<arc:MenuEntry Header={NS}Main.AlbumDeleteCurrent}}" Command="{{Binding DeleteSelectedAlbumCommand}}" />', 1),
    ('Header="把当前筛选存为智能相簿…"', f'Header={NS}Main.AlbumSaveSmart}}', 1),
    ('<TextBlock Text="体检" FontWeight="SemiBold"', f'<TextBlock Text={NS}Main.HealthLabel}}" FontWeight="SemiBold"', 1),
    ('<arc:Button Content="跑一遍" Variant="Ghost" Size="Small"', f'<arc:Button Content={NS}Main.HealthRun}}" Variant="Ghost" Size="Small"', 1),
    ('<arc:Button Content="退出浏览" Variant="Ghost" Size="Small" Click="OnExitHealthClicked"', f'<arc:Button Content={NS}Main.HealthExit}}" Variant="Ghost" Size="Small" Click="OnExitHealthClicked"', 1),
    ('<arc:Button Content="♻ 恢复选中" Variant="Ghost" Size="Small" Click="OnRestoreSelectedClicked"', f'<arc:Button Content={NS}Main.TrashRestoreSelected}}" Variant="Ghost" Size="Small" Click="OnRestoreSelectedClicked"', 1),
    ('PlaceholderText="关键词"', f'PlaceholderText={NS}Main.KeywordPlaceholder}}', 1),
    ('<arc:Button Content="± 选中" Size="Small" Click="OnKeywordSelectedClicked" />', f'<arc:Button Content={NS}Main.KeywordAddSelected}}" Size="Small" Click="OnKeywordSelectedClicked" />', 1),
    ('<arc:Button Content="★ 选中" Size="Small" Click="OnFavoriteSelectedClicked" />', f'<arc:Button Content={NS}Main.FavoriteToggleSelected}}" Size="Small" Click="OnFavoriteSelectedClicked" />', 1),
    ('<arc:MenuEntry Header="打开" Command="{Binding OpenSelectedMenuCommand}" />', f'<arc:MenuEntry Header={NS}Main.MenuOpen}}" Command="{{Binding OpenSelectedMenuCommand}}" />', 1),
    ('<arc:MenuEntry Header="★ 收藏 / 取消收藏" Command="{Binding FavoriteSelectedMenuCommand}" />', f'<arc:MenuEntry Header={NS}Main.MenuFavorite}}" Command="{{Binding FavoriteSelectedMenuCommand}}" />', 1),
    ('<arc:MenuEntry Header="为选中加上方关键词" Command="{Binding KeywordSelectedMenuCommand}" />', f'<arc:MenuEntry Header={NS}Main.MenuKeywordSelected}}" Command="{{Binding KeywordSelectedMenuCommand}}" />', 1),
    ('<arc:MenuEntry Header="加入当前相簿" Command="{Binding AddSelectedToAlbumCommand}" />', f'<arc:MenuEntry Header={NS}Main.MenuAddToAlbum}}" Command="{{Binding AddSelectedToAlbumCommand}}" />', 1),
    ('<arc:MenuEntry Header="评分 ★1" Command="{Binding Rate1SelectedMenuCommand}" />', f'<arc:MenuEntry Header={NS}Main.MenuRate1}}" Command="{{Binding Rate1SelectedMenuCommand}}" />', 1),
    ('<arc:MenuEntry Header="评分 ★2" Command="{Binding Rate2SelectedMenuCommand}" />', f'<arc:MenuEntry Header={NS}Main.MenuRate2}}" Command="{{Binding Rate2SelectedMenuCommand}}" />', 1),
    ('<arc:MenuEntry Header="评分 ★3" Command="{Binding Rate3SelectedMenuCommand}" />', f'<arc:MenuEntry Header={NS}Main.MenuRate3}}" Command="{{Binding Rate3SelectedMenuCommand}}" />', 1),
    ('<arc:MenuEntry Header="评分 ★4" Command="{Binding Rate4SelectedMenuCommand}" />', f'<arc:MenuEntry Header={NS}Main.MenuRate4}}" Command="{{Binding Rate4SelectedMenuCommand}}" />', 1),
    ('<arc:MenuEntry Header="评分 ★5" Command="{Binding Rate5SelectedMenuCommand}" />', f'<arc:MenuEntry Header={NS}Main.MenuRate5}}" Command="{{Binding Rate5SelectedMenuCommand}}" />', 1),
    ('<arc:MenuEntry Header="清除评分" Command="{Binding Rate0SelectedMenuCommand}" />', f'<arc:MenuEntry Header={NS}Main.MenuClearRating}}" Command="{{Binding Rate0SelectedMenuCommand}}" />', 1),
    ('<arc:MenuEntry Header="🚩 打旗标 / 清旗标" Command="{Binding FlagSelectedMenuCommand}" />', f'<arc:MenuEntry Header={NS}Main.MenuFlagToggle}}" Command="{{Binding FlagSelectedMenuCommand}}" />', 1),
    ('<arc:MenuEntry Header="色标 · 红" Command="{Binding LabelRedSelectedMenuCommand}" />', f'<arc:MenuEntry Header={NS}Main.MenuLabelRed}}" Command="{{Binding LabelRedSelectedMenuCommand}}" />', 1),
    ('<arc:MenuEntry Header="色标 · 橙" Command="{Binding LabelOrangeSelectedMenuCommand}" />', f'<arc:MenuEntry Header={NS}Main.MenuLabelOrange}}" Command="{{Binding LabelOrangeSelectedMenuCommand}}" />', 1),
    ('<arc:MenuEntry Header="色标 · 绿" Command="{Binding LabelGreenSelectedMenuCommand}" />', f'<arc:MenuEntry Header={NS}Main.MenuLabelGreen}}" Command="{{Binding LabelGreenSelectedMenuCommand}}" />', 1),
    ('<arc:MenuEntry Header="色标 · 蓝" Command="{Binding LabelBlueSelectedMenuCommand}" />', f'<arc:MenuEntry Header={NS}Main.MenuLabelBlue}}" Command="{{Binding LabelBlueSelectedMenuCommand}}" />', 1),
    ('<arc:MenuEntry Header="清除色标" Command="{Binding LabelClearSelectedMenuCommand}" />', f'<arc:MenuEntry Header={NS}Main.MenuLabelClear}}" Command="{{Binding LabelClearSelectedMenuCommand}}" />', 1),
    ('<arc:MenuEntry Header="♻ 从回收站恢复" Command="{Binding RestoreSelectedMenuCommand}"', f'<arc:MenuEntry Header={NS}Main.MenuRestoreFromTrash}}" Command="{{Binding RestoreSelectedMenuCommand}}"', 1),
    ('<arc:MenuEntry Header="🗑 删除选中" Command="{Binding DeleteSelectedMenuCommand}"', f'<arc:MenuEntry Header={NS}Main.MenuDeleteSelected}}" Command="{{Binding DeleteSelectedMenuCommand}}"', 1),
    ('<TextBlock Text="人物" FontSize="15" FontWeight="SemiBold"', f'<TextBlock Text={NS}People.Title}}" FontSize="15" FontWeight="SemiBold"', 1),
    ('<arc:Button Content="扫描并聚类" Variant="Ghost" Command="{Binding FaceAssetsCommand}" />', f'<arc:Button Content={NS}People.ScanCluster}}" Variant="Ghost" Command="{{Binding FaceAssetsCommand}}" />', 1),
    ('<arc:Button Content="退出人物" Variant="Ghost" Click="OnExitPeopleClicked"', f'<arc:Button Content={NS}People.Exit}}" Variant="Ghost" Click="OnExitPeopleClicked"', 1),
    ('PlaceholderText="填名字"', f'PlaceholderText={NS}People.NamePlaceholder}}', 1),
    ('<arc:Button Content="命名" Command="{Binding RenameCommand}"', f'<arc:Button Content={NS}People.NameBtn}}" Command="{{Binding RenameCommand}}"', 1),
    ('<arc:Button Content="改名" Command="{Binding RenameCommand}"', f'<arc:Button Content={NS}People.RenameBtn}}" Command="{{Binding RenameCommand}}"', 1),
    ('<arc:Button Content="合并" Variant="Ghost" Command="{Binding MergeCommand}" />', f'<arc:Button Content={NS}People.MergeBtn}}" Variant="Ghost" Command="{{Binding MergeCommand}}" />', 1),
    ('<arc:Button Content="忽略" Variant="Ghost" Command="{Binding RemoveCommand}" />', f'<arc:Button Content={NS}People.IgnoreBtn}}" Variant="Ghost" Command="{{Binding RemoveCommand}}" />', 1),
    ('<TextBlock Grid.Row="2" Text="模型自备导入(OpenCV Zoo);同簇自动聚组,可重命名、合并与忽略;重扫自动回填命名。"', f'<TextBlock Grid.Row="2" Text={NS}People.Hint}}"', 1),
    ('<TextBlock Text="场景 · 时段" FontSize="15" FontWeight="SemiBold"', f'<TextBlock Text={NS}Scene.Title}}" FontSize="15" FontWeight="SemiBold"', 1),
    ('<arc:Button DockPanel.Dock="Right" Content="退出" Variant="Ghost" Click="OnCloseScenesClicked" />', f'<arc:Button DockPanel.Dock="Right" Content={NS}Scene.Exit}}" Variant="Ghost" Click="OnCloseScenesClicked" />', 1),
    ('<TextBlock Grid.Row="1" Text="场景(端侧标签分组,点按按关键词进墙)"', f'<TextBlock Grid.Row="1" Text={NS}Scene.SceneHint}}"', 1),
    ('<TextBlock Grid.Row="3" Text="时段(拍摄日期连续段,≥6 张成段)"', f'<TextBlock Grid.Row="3" Text={NS}Scene.TripHint}}"', 1),
    ('Text="图库是空的:重新扫描,或把照片拖进来(自动查重)。"', f'Text={NS}Main.EmptyHint}}', 1),
]
patch("src/CView.Modules.Gallery/Views/GalleryView.axaml", [p for p in gv if not p[0].startswith('xmlns:data')], ensure_ns=False)
# xmlns:codewf 单独插入(行尾自适应)
t = io.open("src/CView.Modules.Gallery/Views/GalleryView.axaml", encoding="utf-8-sig", newline="").read()
if 'xmlns:codewf=' not in t:
    nl = "\r\n" if "\r\n" in t else "\n"
    t = t.replace('xmlns:data="using:CView.Infrastructure.Data"',
                  'xmlns:data="using:CView.Infrastructure.Data"' + nl + '               xmlns:codewf="https://codewf.com"', 1)
    io.open("src/CView.Modules.Gallery/Views/GalleryView.axaml", "w", encoding="utf-8", newline="").write(t)

# ---------- EditorWindow.axaml ----------
ew = [
    ('<TextBlock Grid.Column="0" Text="亮度"', f'<TextBlock Grid.Column="0" Text={NS}Editor.Brightness}}', 1),
    ('<TextBlock Grid.Column="3" Text="对比度"', f'<TextBlock Grid.Column="3" Text={NS}Editor.Contrast}}', 1),
    ('<TextBlock Grid.Column="6" Text="饱和度"', f'<TextBlock Grid.Column="6" Text={NS}Editor.Saturation}}', 1),
    ('<TextBlock Grid.Column="9" Text="色温"', f'<TextBlock Grid.Column="9" Text={NS}Editor.Temperature}}', 1),
    ('<TextBlock Grid.Column="10" Text="色温 −1 冷 / +1 暖;滑杆停手 150ms 后重渲预览。"', f'<TextBlock Grid.Column="10" Text={NS}Editor.TemperatureHint}}', 1),
    ('<TextBlock Grid.Column="0" Text="色相"', f'<TextBlock Grid.Column="0" Text={NS}Editor.Hue}}', 1),
    ('<TextBlock Grid.Column="3" Text="饱和"', f'<TextBlock Grid.Column="3" Text={NS}Editor.HslSat}}', 1),
    ('<TextBlock Grid.Column="6" Text="明度"', f'<TextBlock Grid.Column="6" Text={NS}Editor.Lum}}', 1),
    ('<arc:Button Content="⇋ 镜像" Command="{Binding FlipHorizontalCommand}" />', f'<arc:Button Content={NS}Editor.Mirror}}" Command="{{Binding FlipHorizontalCommand}}" />', 1),
    ('<arc:Button Content="重置" Command="{Binding ResetCommand}" />', f'<arc:Button Content={NS}Editor.Reset}}" Command="{{Binding ResetCommand}}" />', 1),
    ('<arc:Button Content="另存副本" Command="{Binding SaveCopyCommand}" />', f'<arc:Button Content={NS}Editor.SaveCopy}}" Command="{{Binding SaveCopyCommand}}" />', 1),
    ('<arc:Button Content="关闭" Command="{Binding CloseCommand}" />', f'<arc:Button Content={NS}Editor.Close}}" Command="{{Binding CloseCommand}}" />', 1),
]
patch("src/CView.Modules.Gallery/Views/EditorWindow.axaml", ew, ensure_ns=True)

# ---------- ViewerWindow.axaml ----------
vw = [
    ('<Button Content="✎ 编辑" Width="72" Click="OnEditClicked" />', f'<Button Content={NS}Viewer.Edit}}" Width="72" Click="OnEditClicked" />', 1),
    ('<Button Content="关闭" Command="{Binding CloseCommand}" />', f'<Button Content={NS}Viewer.Close}}" Command="{{Binding CloseCommand}}" />', 1),
]
patch("src/CView.Modules.Gallery/Views/ViewerWindow.axaml", vw)

# ---------- GalleryView.axaml.cs ----------
gc = [
    ('await PromptNameAsync("新建相簿", "相簿名", viewModel.ConfirmCreateAlbumAsync);',
     'await PromptNameAsync(Tr.R(Lang.Dialog.NewAlbumTitle), Tr.R(Lang.Dialog.NewAlbumLabel), viewModel.ConfirmCreateAlbumAsync);', 1),
    ('await PromptNameAsync("存为智能相簿", "智能相簿名(存当前筛选与排序)",',
     'await PromptNameAsync(Tr.R(Lang.Dialog.SmartAlbumTitle), Tr.R(Lang.Dialog.SmartAlbumLabel),', 1),
    ('new DialogAction("取消", null, ButtonVariant.Ghost),', 'new DialogAction(Tr.R(Lang.Dialog.Cancel), null, ButtonVariant.Ghost),', 1),
    ('new DialogAction("确定", true, ButtonVariant.Primary),', 'new DialogAction(Tr.R(Lang.Dialog.Ok), true, ButtonVariant.Primary),', 1),
]
t = io.open("src/CView.Modules.Gallery/Views/GalleryView.axaml.cs", encoding="utf-8-sig").read()
if "using Lang =" not in t:
    t = t.replace("namespace CView.Modules.Gallery.Views;",
                  "using Lang = CView.Modules.Gallery.Localization.Language;\nusing Tr = CView.Shell.Localization.Tr;\n\nnamespace CView.Modules.Gallery.Views;", 1)
patch("src/CView.Modules.Gallery/Views/GalleryView.axaml.cs", gc)

# ---------- EditorWindow.axaml.cs ----------
ec = [
    ('Title = "选择 .cube 3D LUT 文件",', 'Title = Tr.R(Lang.Editor.LutPickerTitle),', 1),
]
t = io.open("src/CView.Modules.Gallery/Views/EditorWindow.axaml.cs", encoding="utf-8-sig").read()
if "using Lang =" not in t:
    t = t.replace("namespace CView.Modules.Gallery.Views;",
                  "using Lang = CView.Modules.Gallery.Localization.Language;\nusing Tr = CView.Shell.Localization.Tr;\n\nnamespace CView.Modules.Gallery.Views;", 1)
patch("src/CView.Modules.Gallery/Views/EditorWindow.axaml.cs", ec)

# ---------- GallerySettingsView.axaml.cs ----------
sc = [
    ('Title = "选择包含 SigLIP2 ONNX 的目录",', 'Title = Tr.R(Lang.SettingsDialog.SigLipPickerTitle),', 1),
    ('Vm.StatusLine = "导入失败:目录里没有 .onnx 文件。";', 'Vm.StatusLine = Tr.R(Lang.SettingsDialog.SigLipImportFailed);', 1),
    ('Title = "选择包含 PP-OCR det/rec ONNX 与字典的目录",', 'Title = Tr.R(Lang.SettingsDialog.OcrPickerTitle),', 1),
    ('Vm.StatusLine = $"OCR 导入失败:{error}";', 'Vm.StatusLine = Tr.F(Lang.SettingsDialog.OcrImportFailedFormat, error);', 1),
    ('Title = "选择包含 YOLO 检测模型(yolov8n / yolo11n ONNX)的目录",', 'Title = Tr.R(Lang.SettingsDialog.YoloPickerTitle),', 1),
    ('Vm.StatusLine = $"YOLO 模型导入失败:{error}";', 'Vm.StatusLine = Tr.F(Lang.SettingsDialog.YoloImportFailedFormat, error);', 1),
    ('Title = "选择包含 YuNet(小)与 SFace(大)两个 ONNX 的目录",', 'Title = Tr.R(Lang.SettingsDialog.FacePickerTitle),', 1),
    ('Vm.StatusLine = $"人脸模型导入失败:{error}";', 'Vm.StatusLine = Tr.F(Lang.SettingsDialog.FaceImportFailedFormat, error);', 1),
    ('Title = "选择备份目标目录(照片原件按清单增量拷贝)",', 'Title = Tr.R(Lang.SettingsDialog.VaultBackupPickerTitle),', 1),
    ('Vm.StatusLine = $"备份失败:{ex.Message}";', 'Vm.StatusLine = Tr.F(Lang.SettingsDialog.VaultBackupFailedFormat, ex.Message);', 1),
    ('Title = "选择要校验的备份目录",', 'Title = Tr.R(Lang.SettingsDialog.VaultVerifyPickerTitle),', 1),
    ('Vm.StatusLine = $"校验失败:{ex.Message}";', 'Vm.StatusLine = Tr.F(Lang.SettingsDialog.VaultVerifyFailedFormat, ex.Message);', 1),
    ('? $"人脸模型已安装:{Vm.FaceModelPath}"', '? Tr.F(Lang.SettingsDialog.FaceInstalledFormat, Vm.FaceModelPath)', 1),
    (': "人脸模型未安装:准备 face_detection_yunet 与 face_recognition_sface 两个 ONNX(OpenCV Zoo 发布包)后导入。";', ': Tr.R(Lang.SettingsDialog.FaceMissing);', 1),
    ('? $"OCR 模型已安装:{Vm.OcrModelPath}"', '? Tr.F(Lang.SettingsDialog.OcrInstalledFormat, Vm.OcrModelPath)', 1),
    (': "OCR 模型未安装:准备 det/rec 两个 ONNX 与 ppocr_keys_v1.txt(RapidOCR 发布包)后导入。";', ': Tr.R(Lang.SettingsDialog.OcrMissing);', 1),
    ('? $"模型已安装:{Vm.ModelPath}"', '? Tr.F(Lang.SettingsDialog.ModelInstalledFormat, Vm.ModelPath)', 1),
    (': "模型未安装:准备 SigLIP2 ONNX(约 92MB 图像编码器)后导入。";', ': Tr.R(Lang.SettingsDialog.ModelMissing);', 1),
]
t = io.open("src/CView.Modules.Gallery/Views/GallerySettingsView.axaml.cs", encoding="utf-8-sig").read()
if "using Lang =" not in t:
    t = t.replace("namespace CView.Modules.Gallery.Views;",
                  "using Lang = CView.Modules.Gallery.Localization.Language;\nusing Tr = CView.Shell.Localization.Tr;\n\nnamespace CView.Modules.Gallery.Views;", 1)
patch("src/CView.Modules.Gallery/Views/GallerySettingsView.axaml.cs", sc)

print("批次3 视图层替换完成")
