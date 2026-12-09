# Frostlight Desktop

给 Windows 桌面下一场雪。Frostlight 移植了 Griswold 的经典玻璃彩灯、分层雪花和节日插画。雪会堆在窗口上沿和任务栏附近，松鼠会沿窗跑过。平时可以照常点击桌面和窗口。

![玻璃彩灯、窗口积雪和节日摆件预览](assets/preview.png)

## 下载与使用

1. 在 [GitHub Releases](https://github.com/Linda-0918/frostlight-desktop/releases/latest) 下载最新的 `FrostlightDesktop-版本号-win-x64.zip`，解压后双击 `FrostlightDesktop.exe`。
2. 右键单击任务栏通知区域里的雪花图标，可暂停、调整雪量、开关节日摆件或退出。图标也可能在「显示隐藏的图标」里。

适用于 Windows 10 22H2 和 Windows 11（x64）。下载包是便携版，使用 Windows 自带的 .NET Framework。设置文件位于 `%LOCALAPPDATA%\Frostlight Desktop\settings.txt`。程序离线运行。

## 玩法和壁纸

- 快速甩动窗口会让积雪滑落。鼠标掠过彩灯或松树时，它们会跟着晃动。
- 首次运行默认大雪，显示节日摆件和雪人。灯串默认挂在顶部，可在「节日互动 → 灯串位置」分别打开左右灯串。升级会读取你已保存的开关。
- 右键点击托盘雪花图标，可直接选「圣诞雪橇起飞」或「让雪人挥手」。开启节日彩蛋时，启动后约 12 秒会自动放出一次圣诞雪橇。
- 「更多节日彩蛋」里可以预览北极光、流星、狂风、砸向玻璃的雪球和烟火。霜花会在各显示器的边缘长出，可以用鼠标分别擦掉。高速雪橇会来回跑三趟，扫掉碰到的窗沿和屏幕底部积雪。
- 「雪量」菜单里的「只在窗口背后飘雪」会把飘动的雪花藏到窗口后面，窗沿仍然会积雪。启动时使用你原有的壁纸，只有主动应用照片时才会更换。
- 选择「用鼠标堆雪人」，多屏时可选择在哪块屏幕玩。沿窗沿或屏幕下方按住拖动，拖得越远雪球越大。三个雪球会按滚出的大小叠成雪人。点雪人可取名和换装，按 Esc 退出。
- 在「雪景壁纸」里预览并应用三张真实照片，也可以恢复之前的桌面图片。保持解压后的 `assets/wallpapers` 文件夹与程序一同使用。景深效果能让远处的雪从照片里的树或屋檐后面飘过。[照片来源与授权](assets/wallpapers/CREDITS.md)

壁纸恢复支持 Windows 的单张图片和纯色背景。使用 Windows 聚焦或幻灯片时，仍可在 Frostlight 中预览照片。

## 本地编译

在 64 位 Windows 上用 Git 克隆本仓库，然后在允许执行本地脚本的 PowerShell 会话中运行 `./build.ps1`。生成的程序位于 `dist/FrostlightDesktop.exe`。

## English

Frostlight Desktop brings Griswold's classic glass bulbs, layered snowfall, and holiday illustrations to Windows. Snow settles on window ledges, a squirrel runs along them, and the overlay passes clicks to the apps underneath. Your wallpaper stays in place until you apply a photo.

Download the Windows x64 ZIP from **Releases**, extract it, and run `FrostlightDesktop.exe`. Keep the supplied `assets/wallpapers` folder beside the executable. Windows 10 22H2 and Windows 11 x64 are supported. To build from source on 64-bit Windows, clone this repository with Git and run `./build.ps1` in a PowerShell session that allows local scripts. [Latest release](https://github.com/Linda-0918/frostlight-desktop/releases/latest)

New installations start with heavy snow, ornaments, and lights across the top. Use **Light positions** to enable either side. The tray menu opens **Fly Santa’s sleigh** and **Make the snowman wave** directly. Choose **Build a snowman with the mouse**, select a display, and drag along the bottom or a window ledge to roll a ball. Longer drags make larger balls, and each ball retains its size in the stack. Press Esc to exit. **More surprises** includes wipeable frost on all displays, aurora, shooting stars, gusts, snowballs, fireworks, and the greased sled. Use **Snow wallpapers** to preview, apply, or restore desktop pictures. [Wallpaper credits](assets/wallpapers/CREDITS.md)

Wallpaper restore supports Windows Picture and Solid colour backgrounds. You can preview Frostlight photos while using Spotlight or Slideshow.

## Credits

The C9 bulbs, snow particle profiles, squirrel, holiday illustrations and surprise effects adapt the MIT-licensed artwork and rendering by Chris Kearney. [Griswold source at the adapted revision](https://github.com/chriskearney/griswold/tree/88bdcfcdb96cdda1469b93da445aada269f17a6e) · [MIT license](LICENSE)

Frostlight was originally inspired by the desktop snowfall in [SnowTale](https://github.com/zeyu-snowtale/SnowTale).
