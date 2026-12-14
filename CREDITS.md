# 致谢

本项目在实现过程中参考了以下项目的思路、API 用法与数据来源，特此说明：

## BigScreenClock-For-ClassIsLand2.0
- 作者：Human-air（sokumei）
- 地址：https://github.com/Human-air/BigScreenClock-For-ClassIsLand2.0
- 许可：GPL-3.0

参考内容：
- 从 ClassIsland 的 `IProfileService` / `ILessonsService` 读取课程与时间表的做法
- 从 `Settings.json` 的 `LastWeatherInfo` 读取天气缓存的字段结构
- 天气码（weathercn）到图标/中文描述的映射表思路
- 通过 CI 的 `LucideIconKind` / `FluentIcons` 枚举值取图标字形的方式
- 托盘菜单使用 `NativeMenuItem` 并做重试注册的处理方式
- 地震预警插件的状态通过反射从 `INotificationHostService` 读取的思路

本项目的界面、版式、预警接管、分页轮播、地震倒计时、快闪演示、托盘入口开关、
低配置实现等均为重新编写，但基于上述参考，因此整体沿用以 GPL-3.0 发布。

## 地震预警插件
- 作者：denglihong
- 包名：denglihong.EarthquakeWarning

本项目不引用其程序集，仅在运行时通过反射读取它的 `EarthquakeInfo` 与计算器，
数据以该插件为准。若未安装或已禁用，这部分功能自动静默。

## 字体
本仓库不包含任何字体文件。界面使用 Windows 自带的「微软雅黑 UI」。
如果你要嵌入第三方字体（苹方 / MiSans / OPPO Sans 等），请自行确认该字体的
再分发许可后，把字体文件放进 `Assets/Fonts/` 并在 csproj 与 XAML 中重新引用。

## 依赖
- ClassIsland.PluginSdk 2.1.0.1
- Avalonia 11.3.17
- lunar-csharp 1.7.0
