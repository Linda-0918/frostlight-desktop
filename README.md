# Frostlight Desktop

给 Windows 桌面下一场雪。雪花会停在可见窗口的上沿和任务栏附近，屏幕下方还可以摆上雪人、松树和礼物盒。鼠标快速划过会吹散附近的雪花，桌面和窗口仍可照常点击。

![雪夜木屋与立体节日角色预览](assets/preview.png)

## 下载与使用

1. 在 [GitHub Releases](https://github.com/Linda-0918/frostlight-desktop/releases/latest) 下载最新的 `FrostlightDesktop-版本号-win-x64.zip`，解压后双击 `FrostlightDesktop.exe`。
2. 右键单击任务栏通知区域里的雪花图标，可暂停、调整雪量、开关节日摆件或退出。图标也可能在「显示隐藏的图标」里。

适用于 Windows 10 22H2 和 Windows 11（x64）。下载包是便携版，使用 Windows 自带的 .NET Framework。设置文件位于 `%LOCALAPPDATA%\Frostlight Desktop\settings.txt`。程序离线运行。

## 玩法和壁纸

- 快速甩动窗口会让积雪滑落。鼠标掠过彩灯或松树时，它们会跟着晃动。
- 小企鹅会在窗沿散步，姜饼人会挥手，小麋鹿会跟着鼠标探头。托盘里的「节日互动」可以开关角色和其他特效、切换暖白灯光、派出铲雪车或预览节日彩蛋。
- 选择「开始玩雪」，沿窗沿或屏幕下方拖动滚雪球。拖起现成的雪球可以抛出去，叠好三个就能堆成雪人。点雪人可取名和换装。按 Esc 或切换到另一个窗口即可退出玩雪。
- 在「雪景壁纸」里预览并应用三张真实照片，也可以恢复之前的桌面图片。保持解压后的 `assets/wallpapers` 文件夹与程序一同使用。景深效果能让远处的雪从照片里的树或屋檐后面飘过。[照片来源与授权](assets/wallpapers/CREDITS.md)

壁纸恢复支持 Windows 的单张图片和纯色背景。使用 Windows 聚焦或幻灯片时，仍可在 Frostlight 中预览照片。

## 本地编译

在 64 位 Windows 上用 Git 克隆本仓库，然后在允许执行本地脚本的 PowerShell 会话中运行 `./build.ps1`。生成的程序位于 `dist/FrostlightDesktop.exe`。

## English

Frostlight Desktop adds snowfall, snow on window edges, and original holiday ornaments to the Windows desktop. Move the pointer quickly to scatter nearby flakes. The overlay lets clicks reach the apps underneath.

Download the Windows x64 ZIP from **Releases**, extract it, and run `FrostlightDesktop.exe`. Keep the supplied `assets/wallpapers` folder beside the executable. Windows 10 22H2 and Windows 11 x64 are supported. To build from source on 64-bit Windows, clone this repository with Git and run `./build.ps1` in a PowerShell session that allows local scripts. [Latest release](https://github.com/Linda-0918/frostlight-desktop/releases/latest)

Use the tray menu to send a snowplow, preview the sleigh or countdown, or turn the lights and characters on and off. Choose **Play in the snow** to roll and throw snowballs, stack three for a snowman, and click the snowman to dress it up. Press Esc or switch windows to exit play. The **Snow wallpapers** menu lets you preview, apply, or restore desktop pictures. [Wallpaper credits](assets/wallpapers/CREDITS.md)

Wallpaper restore supports Windows Picture and Solid colour backgrounds. You can preview Frostlight photos while using Spotlight or Slideshow.

MIT license. Inspired by the desktop snowfall in [SnowTale](https://github.com/zeyu-snowtale/SnowTale).
