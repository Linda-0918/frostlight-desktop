# Frostlight Desktop

给 Windows 桌面下一场雪。雪花会停在可见窗口的上沿和任务栏附近，屏幕下方还可以摆上雪人、松树和礼物盒。鼠标快速划过会吹散附近的雪花，桌面和窗口仍可照常点击。

![飘雪、窗口积雪和节日摆件预览](assets/preview.png)

## 下载与使用

1. 在 [GitHub Releases](https://github.com/zhangdi-ch/frostlight-desktop/releases/latest) 下载最新的 `FrostlightDesktop-版本号-win-x64.zip`，解压后双击 `FrostlightDesktop.exe`。
2. 右键单击任务栏通知区域里的雪花图标，可暂停、调整雪量、开关节日摆件或退出。图标也可能在「显示隐藏的图标」里。

适用于 Windows 10 22H2 和 Windows 11（x64）。下载包是便携版，使用 Windows 自带的 .NET Framework。设置文件位于 `%LOCALAPPDATA%\Frostlight Desktop\settings.txt`。程序离线运行。

## 本地编译

在 64 位 Windows 上用 Git 克隆本仓库，然后在允许执行本地脚本的 PowerShell 会话中运行 `./build.ps1`。生成的程序位于 `dist/FrostlightDesktop.exe`。

## English

Frostlight Desktop adds snowfall, snow on window edges, and original holiday ornaments to the Windows desktop. Move the pointer quickly to scatter nearby flakes. The overlay lets clicks reach the apps underneath.

Download the Windows x64 ZIP from **Releases**, extract it, and run `FrostlightDesktop.exe`. Right-click the snowflake in the notification area to pause, choose the snowfall intensity, toggle decorations, or exit. Windows 10 22H2 and Windows 11 x64 are supported. To build from source on 64-bit Windows, clone this repository with Git and run `./build.ps1` in a PowerShell session that allows local scripts. [Latest release](https://github.com/zhangdi-ch/frostlight-desktop/releases/latest)

MIT license. Inspired by the desktop snowfall in [SnowTale](https://github.com/zeyu-snowtale/SnowTale).
