# CMusic 设计原型

## 页面

- [CMusic 主界面](./CMusic.html)
- [Windows 安装器](./CMusic-Installer-Windows.html)
- [macOS 安装器](./CMusic-Installer-macOS.html)
- [Linux 安装器](./CMusic-Installer-Linux.html)

## 安装器设计原则

安装器采用轻量、单屏的桌面窗口，不使用多步骤侧栏、大面积品牌介绍、冗长配置卡片或重复说明。以 CMusic 珊瑚绯、简洁应用图标和克制的动态声波体现音乐产品气质。

- Windows：一个安装位置输入框和一个安装按钮；高级安装选项不在首屏堆叠。
- macOS：Finder 风格 DMG，直接把 CMusic 拖到 Applications。
- Linux：只保留用户级 / 所有用户两种便携部署范围；DEB / RPM 应交由系统包管理器，AppImage 通常直接运行，最终格式待发布方案确定。

页面中的安装进度、拖放反馈均为交互演示，不会真实复制文件、写入系统或启动应用。正式安装包、签名、公证、权限与升级策略仍需结合发布方案实现。

主界面与安装器 HTML 是交互原型；原型确认后，正式 Avalonia 界面应与原型保持一致。两者差异以实际功能和可用性为准，不能为了视觉一致伪造未实现能力。
