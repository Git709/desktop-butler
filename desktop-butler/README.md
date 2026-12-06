<div align="center">

# 桌面管家 · Desktop Butler

**纯手写的 Windows 桌面小工具合集：底部 Dock、毛玻璃收纳挂件、桌面文件整理，外加一套自绘的扁平提示框。**

不用装、不用配环境、没有广告、没有弹窗推广。单个 exe，双击就跑。

![Windows](https://img.shields.io/badge/Windows-10%20%7C%2011-1677FF?style=flat-square)
![.NET Framework](https://img.shields.io/badge/.NET%20Framework-4.x-512BD4?style=flat-square)
![Dependencies](https://img.shields.io/badge/dependencies-0-00B42A?style=flat-square)
![License](https://img.shields.io/badge/license-MIT-FF9A2E?style=flat-square)

[下载 exe](../../releases/latest) · [使用说明](使用说明.md) · [从源码编译](#从源码编译)

</div>

![控制面板](screenshots/panel.png)

## 它解决什么问题

Windows 桌面只有一条任务栏，图标一多就摊成一片；常用的十几个程序和临时下载的文件混在一起，找东西全靠眼扫。

这个工具把"常用程序"和"桌面文件"拆成两条独立的路：

- 常用程序进底部 **Dock**，鼠标一划就到，不占桌面
- 桌面文件进右侧 **挂件**，按类型丢进格子，桌面自然干净

## 功能

### 底部 Dock：常驻区 + 候选区

左半边是手动挑出来的常驻程序，右半边自动收拢桌面上剩下的快捷方式。分区不是摆设：把候选区的图标往左拖，它就变成常驻；往 Dock 外拖，直接移除。

![Dock](screenshots/dock.png)

- 悬停 240ms 出名牌，背景取当前主题的渐变，和 Dock 本身同一套配色
- 快捷方式的目标被卸载了，下次启动自动清理这条死链，不会点出一个报错框
- 图标太多时自动进入滚动，不会把 Dock 撑到屏幕外
- 可以设成贴边自动隐藏，鼠标碰到底边才升起

![悬停名牌](screenshots/nametag.png)

### 右侧挂件：把文件拖进格子

贴屏幕右缘的一条收纳栏，展开后是毛玻璃面板，按"文档 / 图片 / 压缩包 / 安装包"分好格子。把桌面上的文件直接拖进去，它就归到对应位置。

![挂件](screenshots/widget.png)

### 桌面文件整理

按扩展名归类、按日期归档，一次整理完还能 **撤回 5 步** —— 手滑点错不用去回收站里翻。

![整理](screenshots/organize.png)

### 自己画的提示框

系统 MessageBox 那个灰底方框和整套 UI 完全不搭，所以整套提示框是逐像素手绘的：圆角卡片、多层柔和投影、渐变圆形图标（信息 / 警告 / 错误 / 成功四态）、圆角主按钮，支持 Enter 确认、Esc 关闭。

![提示框](screenshots/dialog.png)

![警告提示](screenshots/dialog-warn.png)

### 捐赠支持（可选）

工具一直免费。要是它帮你省了点时间，弹窗里有两张收款码，扫不扫随意。

![捐赠](screenshots/donate.png)

> 仓库里的 `src/qr-alipay.png`、`src/qr-wechat.png` 是作者的收款码。你要编译自己的版本，换成自己的图重编即可；不想显示这个入口，删掉 `src/Suite.cs` 里 `PillButton donate = ...` 那一段就行。

## 下载

1. 打开 [Releases](../../releases/latest)
2. 下载 `桌面管家.exe`
3. 双击运行。第一次会在系统托盘出现图标，右键可以打开控制面板

系统要求：Windows 10 / 11（x64），.NET Framework 4.x —— 系统自带，不用额外装。

程序会把配置写在 `%LOCALAPPDATA%\DeskTidy\`（Dock 列表、主题、是否开机自启等），删掉这个文件夹就是恢复出厂。

## 从源码编译

不需要 Visual Studio，用 Windows 自带的 `csc.exe` 就够：

```powershell
# 在仓库根目录
.\build.ps1
```

脚本会自动找 `C:\Windows\Microsoft.NET\Framework64\v4.0.30319\csc.exe`，产出 `桌面管家.exe`。

手工编译对照：

```powershell
$csc = "C:\Windows\Microsoft.NET\Framework64\v4.0.30319\csc.exe"
& $csc /nologo /target:winexe /platform:anycpu /optimize+ /codepage:65001 `
  /main:DeskSuite.Program `
  /win32icon:src\app.ico /win32manifest:src\app.manifest `
  /resource:src\app.ico,DeskSuite.AppIcon.ico `
  /resource:src\qr-alipay.png,DeskSuite.QrAlipay `
  /resource:src\qr-wechat.png,DeskSuite.QrWechat `
  /r:System.dll /r:System.Core.dll /r:System.Drawing.dll /r:System.Windows.Forms.dll `
  /out:桌面管家.exe `
  src\Program.cs src\Widget.cs src\Dock.cs src\Suite.cs src\FlatDialog.cs src\Donate.cs
```

## 目录结构

```
desktop-butler/
├─ src/
│  ├─ Program.cs      桌面文件整理主窗口（按类型归档、撤回、回桌面）
│  ├─ Widget.cs       右侧毛玻璃收纳挂件
│  ├─ Dock.cs         底部 Dock（常驻/候选分区、拖拽换区、悬停名牌）
│  ├─ Suite.cs        控制面板、托盘、主题、开机自启
│  ├─ FlatDialog.cs   自绘扁平提示框（四态、投影、键盘操作）
│  ├─ Donate.cs       捐赠窗口（双收款码卡片）
│  ├─ app.ico         图标
│  └─ app.manifest    DPI 感知声明
├─ screenshots/       README 里的截图
├─ build.ps1          一键编译
└─ 使用说明.md         完整功能说明
```

## 已知限制

- 只在 Windows 10 22H2 / Windows 11 上验证过
- 多显示器、各屏缩放比例不同时，Dock 的贴边位置可能偏几十像素
- 没有代码签名，首次运行 SmartScreen 会提示"未知发布者"，点"更多信息 → 仍要运行"
- Dock 的图标是从快捷方式里提取的，个别 UWP 应用可能取不到图标

## 反馈

有 bug 或者想要的功能，开个 [Issue](../../issues) 就行。用着顺手的话，点个 Star ⭐ 是对这个项目最直接的鼓励。

## License

[MIT](LICENSE) © 2026