# -*- coding: utf-8 -*-
"""批次4:Gallery VM 字符串 → Tr.R/Tr.F(逐条计数校验)"""
import io, sys
sys.stdout.reconfigure(encoding="utf-8")

L = "Lang.Vm."

def patch(path, pairs, add_usings=True):
    t = io.open(path, encoding="utf-8-sig", newline="").read()
    if add_usings and "using Lang =" not in t:
        anchor = "using ShellLang = CView.Shell.Localization.Language;"
        if anchor in t:
            t = t.replace(anchor, "using Lang = CView.Modules.Gallery.Localization.Language;\nusing Tr = CView.Shell.Localization.Tr;\n" + anchor, 1)
        else:
            anchor = "namespace CView.Modules.Gallery.ViewModels;"
            t = t.replace(anchor, "using Lang = CView.Modules.Gallery.Localization.Language;\nusing Tr = CView.Shell.Localization.Tr;\n\n" + anchor, 1)
    bad = []
    done = 0
    for old, new, want in pairs:
        n = t.count(old)
        if n != want:
            bad.append((old[:70], want, n))
            continue
        t = t.replace(old, new)
        done += 1
    io.open(path, "w", encoding="utf-8", newline="").write(t)
    print("OK %s (%d/%d pairs)" % (path, done, len(pairs)))
    for old, want, n in bad:
        print("  SKIP [%s] want %d got %d" % (old, want, n))

G = "src/CView.Modules.Gallery/ViewModels/GalleryAppViewModel.cs"
g = [
    # —— 排序/筛选/时间/网格/密度标签 ——
    ('= "排序:拍摄时间 ↓";', '= Tr.R(' + L + 'SortCapturedDesc);', 1),
    ('PhotoSort.CapturedDesc => "排序:拍摄时间 ↓",', 'PhotoSort.CapturedDesc => Tr.R(' + L + 'SortCapturedDesc),', 1),
    ('PhotoSort.CapturedAsc => "排序:拍摄时间 ↑",', 'PhotoSort.CapturedAsc => Tr.R(' + L + 'SortCapturedAsc),', 1),
    ('PhotoSort.TitleAsc => "排序:名称 A-Z",', 'PhotoSort.TitleAsc => Tr.R(' + L + 'SortTitleAsc),', 1),
    ('PhotoSort.TitleDesc => "排序:名称 Z-A",', 'PhotoSort.TitleDesc => Tr.R(' + L + 'SortTitleDesc),', 1),
    ('PhotoSort.SizeDesc => "排序:体积 大→小",', 'PhotoSort.SizeDesc => Tr.R(' + L + 'SortSizeDesc),', 1),
    ('PhotoSort.SizeAsc => "排序:体积 小→大",', 'PhotoSort.SizeAsc => Tr.R(' + L + 'SortSizeAsc),', 1),
    ('_ => "排序:类型(图片在前)",', '_ => Tr.R(' + L + 'SortType),', 1),
    ('= "筛选:全部";', '= Tr.R(' + L + 'FilterAllLabel);', 1),
    ('? "筛选:回收站"', '? Tr.R(' + L + 'FilterTrashLabel)', 1),
    ('? "筛选:收藏"', '? Tr.R(' + L + 'FilterFavLabel)', 1),
    ('AssetKind.Image => "筛选:照片",', 'AssetKind.Image => Tr.R(' + L + 'FilterPhotosLabel),', 1),
    ('AssetKind.Video => "筛选:视频",', 'AssetKind.Video => Tr.R(' + L + 'FilterVideosLabel),', 1),
    ('_ => "筛选:全部",', '_ => Tr.R(' + L + 'FilterAllLabel),', 1),
    ('extras.Add($"★≥{rating}");', 'extras.Add(Tr.F(' + L + 'FilterRatingFormat, rating));', 1),
    ('extras.Add(flag == 1 ? "旗标" : "无旗标");', 'extras.Add(Tr.R(flag == 1 ? ' + L + 'FilterFlagged : ' + L + 'FilterUnflagged));', 1),
    ('extras.Add($"色:{label}");', 'extras.Add(Tr.F(' + L + 'FilterColorFormat, label));', 1),
    ('return extras.Count == 0 ? basic : $"{basic}+{string.Join("+", extras)}";',
     'return extras.Count == 0 ? basic : Tr.F(' + L + 'FilterJoinFormat, basic, string.Join("+", extras));', 1),
    ('= "时间:全部";', '= Tr.R(' + L + 'TimeAll);', 4),
    ('MonthLabel = $"时间:{month[..4]}年{month[5..]}月({count})";',
     'MonthLabel = Tr.F(' + L + 'TimeMonthFormat, month[..4], month[5..], count);', 2),
    ('= "网格:方形";', '= Tr.R(' + L + 'GridSquareLabel);', 1),
    ('_ => "网格:方形",', '_ => Tr.R(' + L + 'GridSquareLabel),', 2),
    ('GridMode.Aspect => "网格:比例",', 'GridMode.Aspect => Tr.R(' + L + 'GridAspectLabel),', 2),
    ('GridMode.Waterfall => "网格:瀑布流",', 'GridMode.Waterfall => Tr.R(' + L + 'GridWaterfallLabel),', 2),
    ('GridMode.List => "网格:列表",', 'GridMode.List => Tr.R(' + L + 'GridListLabel),', 2),
    ('-2 => "密度:紧凑",', '-2 => Tr.R(' + L + 'DensityCompact),', 1),
    ('2 => "密度:宽松",', '2 => Tr.R(' + L + 'DensityLoose),', 1),
    ('_ => "密度:标准",', '_ => Tr.R(' + L + 'DensityStandard),', 1),
    ('= "密度:标准";', '= Tr.R(' + L + 'DensityStandard);', 1),
    ('StatusLine = ShowCardText ? "卡片文字浮层:开" : "卡片文字浮层:关";',
     'StatusLine = Tr.R(ShowCardText ? ' + L + 'CardOverlayOn : ' + L + 'CardOverlayOff);', 1),
    # —— 撤销/重做 ——
    ('= "撤销";', '= Tr.R(' + L + 'Undo);', 1),
    ('= "重做";', '= Tr.R(' + L + 'Redo);', 1),
    ('UndoLabel = _undoStack.Count > 0 ? $"撤销:{_undoStack[^1].Description}" : "撤销";',
     'UndoLabel = _undoStack.Count > 0 ? Tr.F(' + L + 'UndoFormat, _undoStack[^1].Description) : Tr.R(' + L + 'Undo);', 1),
    ('RedoLabel = _redoStack.Count > 0 ? $"重做:{_redoStack[^1].Description}" : "重做";',
     'RedoLabel = _redoStack.Count > 0 ? Tr.F(' + L + 'RedoFormat, _redoStack[^1].Description) : Tr.R(' + L + 'Redo);', 1),
    ('StatusLine = $"已撤销:{entry.Description}";', 'StatusLine = Tr.F(' + L + 'UndoneFormat, entry.Description);', 1),
    ('StatusLine = $"已重做:{entry.Description}";', 'StatusLine = Tr.F(' + L + 'RedoneFormat, entry.Description);', 1),
    # —— 计数行(×2)/相簿标签 ——
    ('StatusLine = $"当前 {(_trashMode ? "回收站 " : "")}{_totalVisible} 张";',
     'StatusLine = Tr.F(_trashMode ? ' + L + 'CountInTrashFormat : ' + L + 'CountFormat, _totalVisible);', 2),
    ('= "相簿:全部";', '= Tr.R(' + L + 'AlbumAllLabel);', 2),
    # —— SigLIP 识别 ——
    ('StatusLine = "先打开一个图库再识别。";', 'StatusLine = Tr.R(' + L + 'OpenGalleryFirstAnalyze);', 1),
    ('StatusLine = "先在设置里导入 SigLIP2 ONNX 模型。";', 'StatusLine = Tr.R(' + L + 'ImportSiglipFirst);', 1),
    ('StatusLine = "模型加载失败:文件不是有效的 ONNX?重新导入一次。";', 'StatusLine = Tr.R(' + L + 'ModelLoadFailed);', 1),
    ('StatusLine = $"识别中:待补 {pending.Count} 张…";', 'StatusLine = Tr.F(' + L + 'AnalyzePendingFormat, pending.Count);', 1),
    ('StatusLine = $"识别完成:{done} 张,已分析累计 {session.Store.CountAnalyzedAssets()} 张";',
     'StatusLine = Tr.F(' + L + 'AnalyzeDoneFormat, done, session.Store.CountAnalyzedAssets());', 1),
    ('StatusLine = $"识别失败:{ex.Message}";', 'StatusLine = Tr.F(' + L + 'FailedFormat, ex.Message);', 2),
    # —— OCR ——
    ('StatusLine = "先打开一个图库再识别文字。";', 'StatusLine = Tr.R(' + L + 'OpenGalleryFirstOcr);', 1),
    ('StatusLine = "先在设置里导入 OCR 模型(两个 ONNX + 字典)。";', 'StatusLine = Tr.R(' + L + 'ImportOcrFirst);', 1),
    ('StatusLine = "OCR 模型加载失败:确认 ONNX 与字典是同版本 PP-OCR。";', 'StatusLine = Tr.R(' + L + 'OcrModelLoadFailed);', 1),
    ('StatusLine = $"没有待识别的图片;已完成 {session.OcrTexts.CountAll()} 张。";',
     'StatusLine = Tr.F(' + L + 'OcrNothingPendingFormat, session.OcrTexts.CountAll());', 1),
    ('StatusLine = $"文字识别中:待处理 {images.Count} 张…";', 'StatusLine = Tr.F(' + L + 'OcrStartingFormat, images.Count);', 1),
    ('StatusLine = $"文字识别中:{processed}/{images.Count}…";', 'StatusLine = Tr.F(' + L + 'OcrProgressFormat, processed, images.Count);', 1),
    ('StatusLine = $"识别完成:{processed} 张,累计 {session.OcrTexts.CountAll()} 张已入库;文字已可搜索。";',
     'StatusLine = Tr.F(' + L + 'OcrDoneFormat, processed, session.OcrTexts.CountAll());', 1),
    # —— 人脸 ——
    ('StatusLine = "先打开一个图库再识别人脸。";', 'StatusLine = Tr.R(' + L + 'OpenGalleryFirstFace);', 1),
    ('StatusLine = "先在设置里导入人脸模型(YuNet 检测 + SFace 识别两个 ONNX)。";', 'StatusLine = Tr.R(' + L + 'ImportFaceFirst);', 1),
    ('StatusLine = "人脸模型加载失败:确认两个 ONNX 是 OpenCV Zoo 的 YuNet/SFace。";', 'StatusLine = Tr.R(' + L + 'FaceModelLoadFailed);', 1),
    ('StatusLine = $"人脸识别中:{processed}/{images.Count}…";', 'StatusLine = Tr.F(' + L + 'FaceProgressFormat, processed, images.Count);', 1),
    ('StatusLine = $"人脸就绪:本次 {processed} 张,库内 {embeddings.Count} 张脸,{named} 位命名人物;"',
     'StatusLine = Tr.F(' + L + 'FaceReadyFormat, processed, embeddings.Count, named)', 1),
    ('(images.Count == 0 ? "全部已扫。" : "还有更多,再点一次继续。")',
     '(images.Count == 0 ? Tr.R(' + L + 'FaceAllScanned) : Tr.R(' + L + 'FaceMoreRemaining))', 1),
    ('StatusLine = $"人脸识别失败:{ex.Message}";', 'StatusLine = Tr.F(' + L + 'FaceFailedFormat, ex.Message);', 1),
    ('StatusLine = "先打开一个图库。";', 'StatusLine = Tr.R(' + L + 'OpenGalleryFirst);', 2),
    ('StatusLine = "还没有人脸数据:先在设置页导入模型,点「扫描并聚类」。";', 'StatusLine = Tr.R(' + L + 'NoFacesYet);', 1),
    ('$"未命名 #{cluster}"', 'Tr.F(' + L + 'UnnamedClusterFormat, cluster)', 1),
    ('? "人脸都扫过了;还没聚出 ≥2 张的组,阈值内单张不立组。"', '? Tr.R(' + L + 'FaceNoGroups)', 1),
    (': $"{PeopleGroups.Count} 个分组;未命名组填名字回车命名,合并 = 先点 A 的「合并」再点 B 的。";',
     ': Tr.F(' + L + 'FaceGroupsHintFormat, PeopleGroups.Count);', 1),
    ('StatusLine = "先在输入框填名字。";', 'StatusLine = Tr.R(' + L + 'EnterNameFirst);', 1),
    ('StatusLine = $"已命名「{name}」。";', 'StatusLine = Tr.F(' + L + 'NamedFormat, name);', 1),
    ('StatusLine = "未命名组先命名,再参与合并。";', 'StatusLine = Tr.R(' + L + 'NameBeforeMerge);', 1),
    ('StatusLine = $"合并:已选「{group.Name}」,再点另一组的「合并」完成。";',
     'StatusLine = Tr.F(' + L + 'MergeSelectedFormat, group.Name);', 1),
    ('StatusLine = "合并取消(同一组)。";', 'StatusLine = Tr.R(' + L + 'MergeCancelled);', 1),
    ('StatusLine = "已合并;同名不同簇的脸并进了一组。";', 'StatusLine = Tr.R(' + L + 'Merged);', 1),
    ('StatusLine = group.IsNamed ? $"已移除人物「{group.Name}」;脸回到未命名池。" : "已忽略该簇。";',
     'StatusLine = group.IsNamed ? Tr.F(' + L + 'RemovedPersonFormat, group.Name) : Tr.R(' + L + 'ClusterIgnored);', 1),
    ('MergeHint = PendingMerge is null ? string.Empty : $"合并来源「{PendingMerge.Name}」:再点另一组的「合并」完成,重点同组取消。";',
     'MergeHint = PendingMerge is null ? string.Empty : Tr.F(' + L + 'MergeHintFormat, PendingMerge.Name);', 1),
    # —— 码 / 物体 ——
    ('StatusLine = "先打开一个图库再识别码。";', 'StatusLine = Tr.R(' + L + 'OpenGalleryFirstBarcode);', 1),
    ('StatusLine = $"码识别中:{processed}/{images.Count},已命中 {hits}…";',
     'StatusLine = Tr.F(' + L + 'BarcodeProgressFormat, processed, images.Count, hits);', 1),
    ('StatusLine = $"码识别完成:本次 {processed} 张,{hits} 张含码;累计 {session.Barcodes.CountAll()} 张入库,内容已可搜索。";',
     'StatusLine = Tr.F(' + L + 'BarcodeDoneFormat, processed, hits, session.Barcodes.CountAll());', 1),
    ('StatusLine = $"码识别失败:{ex.Message}";', 'StatusLine = Tr.F(' + L + 'BarcodeFailedFormat, ex.Message);', 1),
    ('StatusLine = "先打开一个图库再检测物体。";', 'StatusLine = Tr.R(' + L + 'OpenGalleryFirstYolo);', 1),
    ('StatusLine = "先在设置里导入 YOLO 检测模型(单 ONNX,yolov8n / yolo11n)。";', 'StatusLine = Tr.R(' + L + 'ImportYoloFirst);', 1),
    ('StatusLine = "YOLO 模型加载失败:确认 ONNX 是 v8/v11 检测导出。";', 'StatusLine = Tr.R(' + L + 'YoloModelLoadFailed);', 1),
    ('$"物体-{name}"', 'Tr.F(' + L + 'ObjectTagFormat, name)', 1),
    ('StatusLine = $"物体检测中:{processed}/{images.Count},{hitCount} 张有货…";',
     'StatusLine = Tr.F(' + L + 'YoloProgressFormat, processed, images.Count, hitCount);', 1),
    ('StatusLine = $"物体检测完成:本次 {processed} 张,{hitCount} 张检出;「物体-人/车/猫…」已可搜索;再点一次扫下一批。";',
     'StatusLine = Tr.F(' + L + 'YoloDoneFormat, processed, hitCount);', 1),
    ('StatusLine = $"物体检测失败:{ex.Message}";', 'StatusLine = Tr.F(' + L + 'YoloFailedFormat, ex.Message);', 1),
    # —— 场景/时段 ——
    ('? "还没有分组:场景分组要先把照片跑一遍端侧识别,时段要照片带拍摄时间且成段。"',
     '? Tr.R(' + L + 'NoGroupsYet)', 1),
    (': $"{SceneGroups.Count} 个场景组、{TripGroups.Count} 个时段;点场景组按关键词进墙浏览。";',
     ': Tr.F(' + L + 'SceneGroupsHintFormat, SceneGroups.Count, TripGroups.Count);', 1),
    ('StatusLine = $"场景「{tag}」:{SceneGroups.FirstOrDefault(g => g.Tag == tag)?.Count} 张,已按关键词进墙。";',
     'StatusLine = Tr.F(' + L + 'SceneEnteredFormat, tag, SceneGroups.FirstOrDefault(g => g.Tag == tag)?.Count);', 1),
    # —— 备份/校验 ——
    ('throw new InvalidOperationException("先打开一个图库再备份。");', 'throw new InvalidOperationException(Tr.R(' + L + 'OpenGalleryFirstBackup));', 1),
    ('StatusLine = $"备份完成:新拷贝 {copied} 个文件,清单共 {total} 条 → {backupRoot}";',
     'StatusLine = Tr.F(' + L + 'BackupDoneFormat, copied, total, backupRoot);', 1),
    ('throw new InvalidOperationException("先打开一个图库再校验。");', 'throw new InvalidOperationException(Tr.R(' + L + 'OpenGalleryFirstVerify));', 1),
    ('? $"备份完好:{report.Total} 条全部在位。"', '? Tr.F(' + L + 'BackupOkFormat, report.Total)', 1),
    (': $"备份有异常:共 {report.Total} 条,丢失 {report.Missing}、体积不符 {report.SizeMismatch};建议重新备份。";',
     ': Tr.F(' + L + 'BackupIssuesFormat, report.Total, report.Missing, report.SizeMismatch);', 1),
    ('throw new DirectoryNotFoundException("找不到 Resources/Models/SigLIP2 标签资源。");', 'throw new DirectoryNotFoundException(Tr.R(' + L + 'TagAssetsMissing));', 1),
    # —— 收藏/评分/旗标/色标 ——
    ('StatusLine = "先勾选资产,再收藏。";', 'StatusLine = Tr.R(' + L + 'FavSelectFirst);', 1),
    ('makeFavorite ? $"收藏 {ids.Count} 张" : $"取消收藏 {ids.Count} 张",',
     'makeFavorite ? Tr.F(' + L + 'FavOnFormat, ids.Count) : Tr.F(' + L + 'FavOffFormat, ids.Count),', 1),
    ('StatusLine = makeFavorite ? $"已收藏 {ids.Count} 张" : $"已取消收藏 {ids.Count} 张";',
     'StatusLine = Tr.F(makeFavorite ? ' + L + 'FavDoneFormat : ' + L + 'FavUndoneFormat, ids.Count);', 1),
    ('StatusLine = "先勾选资产,再打分(键盘 0-5)。";', 'StatusLine = Tr.R(' + L + 'RatingSelectFirst);', 1),
    ('$"评分 ★{rating} × {ids.Count}",', 'Tr.F(' + L + 'RatingEntryFormat, rating, ids.Count),', 1),
    ('StatusLine = rating == 0 ? $"已清除 {ids.Count} 张评分" : $"已评 ★{rating} × {ids.Count} 张";',
     'StatusLine = Tr.F(rating == 0 ? ' + L + 'RatingClearedFormat : ' + L + 'RatingDoneFormat, rating == 0 ? ids.Count : rating, ids.Count);', 1),
    ('StatusLine = "先勾选资产,再打旗标(键盘 F)。";', 'StatusLine = Tr.R(' + L + 'FlagSelectFirst);', 1),
    ('value == 1 ? $"旗标 {ids.Count} 张" : $"清除旗标 {ids.Count} 张",',
     'value == 1 ? Tr.F(' + L + 'FlagOnFormat, ids.Count) : Tr.F(' + L + 'FlagOffFormat, ids.Count),', 1),
    ('StatusLine = value == 1 ? $"已标旗 {ids.Count} 张" : $"已清旗 {ids.Count} 张";',
     'StatusLine = Tr.F(value == 1 ? ' + L + 'FlagDoneFormat : ' + L + 'FlagClearedFormat, ids.Count);', 1),
    ('StatusLine = "先勾选资产,再打色标。";', 'StatusLine = Tr.R(' + L + 'LabelSelectFirst);', 1),
    ('string.IsNullOrEmpty(label) ? $"清除色标 × {ids.Count}" : $"色标 {label} × {ids.Count}",',
     'string.IsNullOrEmpty(label) ? Tr.F(' + L + 'LabelClearEntryFormat, ids.Count) : Tr.F(' + L + 'LabelSetEntryFormat, label, ids.Count),', 1),
    ('StatusLine = string.IsNullOrEmpty(label) ? $"已清除 {ids.Count} 张色标" : $"已设色标 {label} × {ids.Count} 张";',
     'StatusLine = Tr.F(string.IsNullOrEmpty(label) ? ' + L + 'LabelClearedFormat : ' + L + 'LabelDoneFormat, label, ids.Count);', 1),
    # —— 关键词 ——
    ('StatusLine = ids.Count == 0 ? "先勾选资产。" : "先输入关键词。";',
     'StatusLine = ids.Count == 0 ? Tr.R(' + L + 'SelectFirst) : Tr.R(' + L + 'KeywordInputFirst);', 1),
    ('add ? $"关键词「{keyword}」+{ids.Count} 张" : $"关键词「{keyword}」-{ids.Count} 张",',
     'add ? Tr.F(' + L + 'KeywordEntryPlusFormat, keyword, ids.Count) : Tr.F(' + L + 'KeywordEntryMinusFormat, keyword, ids.Count),', 1),
    ('? $"已把「{keyword}」加到 {ids.Count} 张"', '? Tr.F(' + L + 'KeywordAddedFormat, keyword, ids.Count)', 1),
    (': $"已从 {ids.Count} 张移除「{keyword}」";', ': Tr.F(' + L + 'KeywordRemovedFormat, keyword, ids.Count);', 1),
    # —— 导入/删除/恢复 ——
    ('StatusLine = session is null ? "先打开一个图库,再拖入照片。" : string.Empty;',
     'StatusLine = session is null ? Tr.R(' + L + 'OpenGalleryFirstDrop) : string.Empty;', 1),
    ('HealthLabel = "体检";', 'HealthLabel = Tr.R(' + L + 'Health);', 5),
    ('StatusLine = $"导入完成:新 {copied},重复跳过 {duplicates},失败 {failed}";',
     'StatusLine = Tr.F(' + L + 'ImportDoneFormat, copied, duplicates, failed);', 1),
    ('StatusLine = "已在回收站;要找回用「恢复选中」。";', 'StatusLine = Tr.R(' + L + 'TrashAlready);', 1),
    ('$"删除 {ids.Count} 张",', 'Tr.F(' + L + 'DeleteEntryFormat, ids.Count),', 1),
    ('StatusLine = $"已删除 {removed} 张进回收站,可见 {_totalVisible} 张";',
     'StatusLine = Tr.F(' + L + 'DeletedFormat, removed, _totalVisible);', 1),
    ('StatusLine = ids.Count == 0 ? "先勾选要恢复的资产。" : string.Empty;',
     'StatusLine = ids.Count == 0 ? Tr.R(' + L + 'RestoreSelectFirst) : string.Empty;', 1),
    ('$"恢复 {ids.Count} 张",', 'Tr.F(' + L + 'RestoreEntryFormat, ids.Count),', 1),
    ('StatusLine = $"已恢复 {ids.Count} 张,回收站剩 {_totalVisible} 张";',
     'StatusLine = Tr.F(' + L + 'RestoredFormat, ids.Count, _totalVisible);', 1),
    # —— 智能相簿/相簿 ——
    ('StatusLine = $"已存为智能相簿「{name}」";', 'StatusLine = Tr.F(' + L + 'SmartAlbumSavedFormat, name);', 1),
    ('StatusLine = "智能相簿规则已失效,跳过应用。";', 'StatusLine = Tr.R(' + L + 'SmartAlbumRuleInvalid);', 1),
    ('AlbumLabel = $"相簿:{rule.Name}(智能)";', 'AlbumLabel = Tr.F(' + L + 'AlbumSmartFormat, rule.Name);', 1),
    ('? "全部"', '? Tr.R(Lang.Main.AlbumAll)', 1),
    ('?? "相簿";', '?? Tr.R(' + L + 'AlbumFallback);', 1),
    ('AlbumLabel = $"相簿:{name}";', 'AlbumLabel = Tr.F(' + L + 'AlbumNamedFormat, name);', 2),
    ('StatusLine = $"已创建相簿「{name}」,勾选资产后点「加入选中」。";',
     'StatusLine = Tr.F(' + L + 'AlbumCreatedFormat, name);', 1),
    ('StatusLine = "已删除相簿(资产不受影响)。";', 'StatusLine = Tr.R(' + L + 'AlbumDeleted);', 1),
    ('StatusLine = ids.Count == 0 ? "先勾选要加入的资产。" : "先点击一个相簿芯片。";',
     'StatusLine = ids.Count == 0 ? Tr.R(' + L + 'AddToAlbumSelectFirst) : Tr.R(' + L + 'AlbumChipFirst);', 1),
    ('StatusLine = $"已加入 {ids.Count} 张到相簿。";', 'StatusLine = Tr.F(' + L + 'AlbumAddedFormat, ids.Count);', 1),
    ('StatusLine = $"已从相簿移除 {ids.Count} 张。";', 'StatusLine = Tr.F(' + L + 'AlbumRemovedFormat, ids.Count);', 1),
    # —— 监听/自动同步 ——
    ('StatusLine = "该目录不支持实时监听,改动后请手动「重新扫描」。";', 'StatusLine = Tr.R(' + L + 'WatchUnsupported);', 1),
    ('StatusLine = $"自动同步:入库 {report.Upserted},回收站 +{afterDeleted - beforeDeleted},现 {_totalVisible} 张";',
     'StatusLine = Tr.F(' + L + 'AutoSyncFormat, report.Upserted, afterDeleted - beforeDeleted, _totalVisible);', 1),
    ('StatusLine = $"自动同步失败({ex.Message}),稍后再改一次文件即可重试。";',
     'StatusLine = Tr.F(' + L + 'AutoSyncFailedFormat, ex.Message);', 1),
    # —— 体检 ——
    ('StatusLine = "先打开一个图库再体检。";', 'StatusLine = Tr.R(' + L + 'OpenGalleryFirstHealth);', 1),
    ('StatusLine = $"体检中:{p.Phase} {p.Scanned}/{p.Total}";',
     'StatusLine = Tr.F(' + L + 'HealthProgressFormat, p.Phase, p.Scanned, p.Total);', 1),
    ('? $"体检完成:{report.Scanned} 张图片全干净,补指纹 {report.FingerprintsAdded} 条"',
     '? Tr.F(' + L + 'HealthCleanFormat, report.Scanned, report.FingerprintsAdded)', 1),
    (': $"体检完成:发现 {report.Groups.Sum(g => g.AssetIds.Count)} 项待处理,补指纹 {report.FingerprintsAdded} 条;点芯片浏览。";',
     ': Tr.F(' + L + 'HealthFindingsFormat, report.Groups.Sum(g => g.AssetIds.Count), report.FingerprintsAdded);', 1),
    ('StatusLine = $"体检失败:{ex.Message}";', 'StatusLine = Tr.F(' + L + 'HealthFailedFormat, ex.Message);', 1),
    ('''        HealthLabel = $"体检:{item.Kind switch
        {
            "blur" => "模糊",
            "bigvideo" => "超大视频",
            "similar" => "相似",
            "duplicate" => "重复",
            _ => "损坏",
        }} {records.Count} 张";''',
     '''        HealthLabel = Tr.F(''' + L + '''HealthViewFormat, item.Kind switch
        {
            "blur" => Tr.R(''' + L + '''HealthBlur),
            "bigvideo" => Tr.R(''' + L + '''HealthBigVideo),
            "similar" => Tr.R(''' + L + '''HealthSimilar),
            "duplicate" => Tr.R(''' + L + '''HealthDuplicate),
            _ => Tr.R(''' + L + '''HealthCorrupt),
        }, records.Count);''', 1),
    ('StatusLine = $"体检浏览:{records.Count} 张;右键删除后芯片张数会跟新。";',
     'StatusLine = Tr.F(' + L + 'HealthBrowseFormat, records.Count);', 1),
    # —— 扫描/月份头 ——
    ('StatusLine = $"扫描中… 已入库 {report.Upserted} 个");',
     'StatusLine = Tr.F(' + L + 'ScanProgressFormat, report.Upserted));', 1),
    ('StatusLine = $"扫描完成:入库 {report.Upserted},移入回收站 {report.Removed},可见 {_totalVisible} 张";',
     'StatusLine = Tr.F(' + L + 'ScanDoneFormat, report.Upserted, report.Removed, _totalVisible);', 1),
    ('"$"{monthKey[..4]}年{monthKey[5..]}月 · {count} 张"));',
     'Tr.F(' + L + 'MonthHeaderFormat, monthKey[..4], monthKey[5..], count));', 1),
]
patch(G, g)

# —— EditorViewModel ——
E = "src/CView.Modules.Gallery/ViewModels/EditorViewModel.cs"
e = [
    ('private static readonly string[] CurvePresets = ["无", "提亮", "压暗"];',
     'private static readonly string[] CurvePresets = [Tr.R(' + L + 'CurvePresetNone), Tr.R(' + L + 'CurvePresetBrighten), Tr.R(' + L + 'CurvePresetDarken)];', 1),
    ('?? throw new InvalidDataException("编辑器无法解码该图片。");', '?? throw new InvalidDataException(Tr.R(' + L + 'EditorDecodeFailed));', 1),
    ('public partial string CurveLabel { get; private set; } = "曲线:无";',
     'public partial string CurveLabel { get; private set; } = Tr.R(' + L + 'CurveNone);', 1),
    ('public partial string TransformLabel { get; private set; } = "几何:原样";',
     'public partial string TransformLabel { get; private set; } = Tr.R(' + L + 'GeometryOriginal);', 1),
    ('public partial string CubeLabel { get; private set; } = "LUT:无";',
     'public partial string CubeLabel { get; private set; } = Tr.R(' + L + 'LutNone);', 1),
    ('public partial string HslLabel { get; private set; } = "HSL:无";',
     'public partial string HslLabel { get; private set; } = Tr.R(' + L + 'HslNone);', 1),
    ('public partial string CropLabel { get; private set; } = "裁剪:未设";',
     'public partial string CropLabel { get; private set; } = Tr.R(' + L + 'CropUnset);', 1),
    ('public static readonly string[] HslChannelNames = ["红", "橙", "黄", "绿", "青", "蓝", "紫", "品红"];',
     'public static readonly string[] HslChannelNames = [Tr.R(' + L + 'HslRed), Tr.R(' + L + 'HslOrange), Tr.R(' + L + 'HslYellow), Tr.R(' + L + 'HslGreen), Tr.R(' + L + 'HslCyan), Tr.R(' + L + 'HslBlue), Tr.R(' + L + 'HslPurple), Tr.R(' + L + 'HslMagenta)];', 1),
    ('StatusHint = "已框选裁剪;另存副本生效。";', 'StatusHint = Tr.R(' + L + 'CropSelected);', 1),
    ('StatusHint = "已清除裁剪框。";', 'StatusHint = Tr.R(' + L + 'CropCleared);', 1),
    ('? $"裁剪:{CropW * 100:F0}% × {CropH * 100:F0}%"', '? Tr.F(' + L + 'CropPercentFormat, CropW * 100, CropH * 100)', 1),
    (': "裁剪:未设";', ': Tr.R(' + L + 'CropUnset);', 1),
    ('.Select(p => $"{p.name}")', '.Select(p => p.name)', 1),
    ('HslLabel = touched.Count == 0 ? "HSL:无" : $"HSL:{string.Join("/", touched)}";',
     'HslLabel = touched.Count == 0 ? Tr.R(' + L + 'HslNone) : Tr.F(' + L + 'HslJoinedFormat, string.Join("/", touched));', 1),
    ('CurveLabel = $"曲线:{CurvePresets[_curveIndex]}";', 'CurveLabel = Tr.F(' + L + 'CurveFormat, CurvePresets[_curveIndex]);', 1),
    ('CubeLabel = $"LUT:{Path.GetFileNameWithoutExtension(path)}({_cube.Size}³)";',
     'CubeLabel = Tr.F(' + L + 'LutFileFormat, Path.GetFileNameWithoutExtension(path), _cube.Size);', 1),
    ('StatusHint = $"LUT 导入失败:{ex.Message}";', 'StatusHint = Tr.F(' + L + 'LutImportFailedFormat, ex.Message);', 1),
    ('var rotation = _rotationQuarter == 0 ? string.Empty : $"旋转 {_rotationQuarter * 90}°";',
     'var rotation = _rotationQuarter == 0 ? string.Empty : Tr.F(' + L + 'RotationFormat, _rotationQuarter * 90);', 1),
    ('var flip = _flipH ? " · 镜像" : string.Empty;', 'var flip = _flipH ? Tr.R(' + L + 'MirrorSuffix) : string.Empty;', 1),
    ('TransformLabel = "几何:" + (rotation.Length == 0 && flip.Length == 0',
     'TransformLabel = Tr.R(' + L + 'GeometryPrefix) + (rotation.Length == 0 && flip.Length == 0', 1),
    ('? "原样"', '? Tr.R(' + L + 'GeometryPlain)', 1),
    ('CurveLabel = "曲线:无";', 'CurveLabel = Tr.R(' + L + 'CurveNone);', 1),
    ('CubeLabel = "LUT:无";', 'CubeLabel = Tr.R(' + L + 'LutNone);', 1),
    ('StatusHint = "已重置。";', 'StatusHint = Tr.R(' + L + 'ResetDone);', 1),
    ('StatusHint = "渲染全分辨率中…";', 'StatusHint = Tr.R(' + L + 'RenderingFull);', 1),
    ('StatusHint = $"已另存副本:{Path.GetFileName(target)};稍后自动进库。";',
     'StatusHint = Tr.F(' + L + 'SavedCopyFormat, Path.GetFileName(target));', 1),
    ('StatusHint = $"另存失败:{ex.Message}";', 'StatusHint = Tr.F(' + L + 'SaveFailedFormat, ex.Message);', 1),
]
patch(E, e)

# —— ViewerViewModel ——
V = "src/CView.Modules.Gallery/ViewModels/ViewerViewModel.cs"
v = [
    ('public string SlideshowLabel => SlideshowSeconds == 0 ? "▶ 幻灯" : $"⏸ 幻灯 {SlideshowSeconds}s";',
     'public string SlideshowLabel => SlideshowSeconds == 0 ? Tr.R(' + L + 'SlideshowStart) : Tr.F(' + L + 'SlideshowStopFormat, SlideshowSeconds);', 1),
]
patch(V, v)

# —— HealthGroupViewModel ——
H = "src/CView.Modules.Gallery/ViewModels/HealthGroupViewModel.cs"
h = [
    ('? $"{Title}·在库 {LiveCount}" : Title;', '? Tr.F(' + L + 'HealthLiveFormat, Title, LiveCount) : Title;', 1),
]
patch(H, h)

print("批次4 VM 替换完成")
