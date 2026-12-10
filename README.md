# 国标麻将 · GuoBiao Mahjong

四人国标麻将对局，PC（Windows）与 Android 双端同源实现：规则判定、结算、NPC 调度与存档逻辑两端共用，界面与音频通道分别按平台适配。

- Version: **v2.7**
- PC: Windows 10 / 11（.NET Framework 4.x，WinForms）
- Android: net8.0-android34.0（Android 9 及以上）
- Stack: C#

## Repository Layout

```
├─ PC源码/                 # WinForms 桌面端源码（规则、界面、音频、存档）
├─ 安卓源码/
│  └─ GuoBiaoMahjong.Android/   # Android 工程（Activity、Canvas 渲染、MediaPlayer/SoundPool）
├─ 资源/
│  ├─ 配音/               # PC 端牌名与动作语音（WAV）
│  └─ 音乐/               # 庆祝 / 离场 / 通关配乐（WAV）
├─ 成品/                  # 编译好的 PC exe 与签名 APK
├─ LICENSE                # GPL-3.0
└─ README.md
```

## Shared Core Modules

| Source file | Responsibility |
|---|---|
| `Game.cs` | 对局状态、座位、NPC 出场池、里程碑与淘汰记录、历史高分榜 |
| `GameFlow.cs` | 摸打、吃碰杠胡流程、结算、里程碑庆祝 / 负债离场 / 打穿判定 |
| `GameRules.cs` / `RulesInfo.cs` | 番型识别与国标番种规则说明 |
| `Fans.cs` / `Tiles.cs` | 番分计算与牌张编码工具 |
| `GameSave.cs` | 对局存档读写；独立持久化的历史高分榜；更新忽略版本偏好 |
| `AppVersion.cs` / `UpdateCore.cs` | 版本号与远程更新清单解析、拉取、忽略版本判定（PC/安卓共用） |
| `Sound.cs` | PC 端语音与背景音乐通道（MCI） |
| `UpdateChecker.cs` | PC 端启动后台版本检查与更新提示框（PC 独有） |
| `Ui.cs` / `UiPaint.cs` | PC 端界面布局、牌桌/结算/通关页绘制与全键盘焦点导航 |

## Android Modules

| Source file | Responsibility |
|---|---|
| `MainActivity.cs` | 游戏状态机、菜单 / 对局 / 通关页 Canvas 渲染、触屏与按键导航 |
| `DroidVoice.cs` | SoundPool 短语音 + MediaPlayer 背景音乐通道 |
| `WinFormsShim.cs` | 共享代码在 Android 侧的轻量适配垫片 |

## Features

- 国标 8 番起胡，底分 8 分，含常见番型判定
- 16 名 NPC 轮换出场，自适应难度（连败转轻松、连胜回标准）
- 里程碑庆祝（每满 100 分一档）、负债离场、全部 NPC 淘汰后的打穿通关
- 牌名 / 动作短语音，庆祝、离场、通关三套背景音乐
- 本机历史高分榜，取前六名，与当前昵称无关，新开游戏不清空
- 启动自动检查版本更新，可忽略指定版本；PC 端支持方向键 + 回车全键盘操作

## License

GPL-3.0
