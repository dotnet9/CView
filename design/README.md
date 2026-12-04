# CMusic 设计原型

## 页面

- [CMusic 主界面](./CMusic.html)
- [Windows 安装器](./CMusic-Installer-Windows.html)
- [macOS 安装器](./CMusic-Installer-macOS.html)
- [Linux 安装器](./CMusic-Installer-Linux.html)

三个安装器页面均为独立 HTML，可直接在浏览器中打开，不依赖外部 CSS、JS 或图片资源。安装、进度、完成等状态仅用于评审交互与视觉，不会写入系统、复制应用文件或启动真实程序。

## 平台交付边界

当前仓库的 `build.ps1` 通过 `dotnet publish -r win-x64` 发布 CMusic，并将发布目录压缩为 ZIP。尚未看到 Linux / macOS 的正式发布脚本，也没有 DEB、RPM、AppImage 或 DMG 的交付契约。

因此：
- Windows 页面展示的是拟议中的图形安装向导；正式交付方式仍需决定是否从 ZIP 改为安装器。
- macOS 页面展示 DMG 拖放安装的概念流程，不代表已有可签名、公证的 DMG。
- Linux 页面保留用户级 / 系统级安装选择，发行包格式明确标记为待定。

正式实现前，应先确定各平台运行时依赖、原生媒体组件、签名/公证、升级与卸载策略，再把页面中的示意选项映射到真实发布流程。

## 视觉方向

沿用 CMusic 品牌珊瑚绯 `#E85570`、深色音乐空间、唱片纹理与动态声波；各平台保留自己的安装习惯，不做三张完全相同的换色页面。
