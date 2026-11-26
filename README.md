# PunctGuard

**在 VS 2026 / VS Code / Keil 里敲代码时，标点永远是英文半角；想打中文全角，按住右 Ctrl 就行。输入法随便留在中文状态，不用来回切。**

[![Release](https://img.shields.io/github/v/release/liangweichuan/PunctGuard?label=release)](https://github.com/liangweichuan/PunctGuard/releases/latest)
[![License](https://img.shields.io/badge/license-MIT-green)](LICENSE)
[![Platform](https://img.shields.io/badge/platform-Windows%2010%20%7C%2011-0078D4)](#)
[![.NET](https://img.shields.io/badge/.NET%20Framework-4.x-512BD4)](#)

**[⬇ 下载最新版](https://github.com/liangweichuan/PunctGuard/releases/latest)** —— 单文件 exe，约 36 KB，零依赖，解压即用。

![PunctGuard 效果示意](docs/preview.svg)

## 30 秒上手

1. 从 [Releases](https://github.com/liangweichuan/PunctGuard/releases/latest) 下载 `PunctGuard.exe`
2. 双击运行（Windows 可能提示"未知发布者"——没有买代码签名证书，点「更多信息 → 仍要运行」）
3. 右下角托盘出现蓝色圆形图标（里面是「。A」），去写代码

想开机自启：右键托盘图标 → 勾「开机自动启动」。

| 你的操作 | 实际打出来的 |
| --- | --- |
| 直接按 `,` `.` `;` `[` `!` `(` … | **永远是英文半角标点** |
| **按住右 Ctrl**（默认，可改）再按 | **中文全角标点** `，` `。` `；` `【` `！` `（` … |

---

## 目录

- [支持的编辑器](#支持的编辑器)
- [1. 它是怎么做到的](#1-它是怎么做到的)
- [2. 为什么不用现成的方案](#2-为什么不用现成的方案)
- [3. 文件说明](#3-文件说明)
- [4. 怎么用](#4-怎么用)
- [5. 配置说明](#5-配置说明punctguardini)
- [6. 自检](#6-自检)
- [7. 常见问题](#7-常见问题)
- [8. 已知限制 / 排错](#8-已知限制--排错)
- [9. 隐私](#9-隐私)
- [10. 卸载](#10-卸载)

---

## 支持的编辑器

| 编辑器 | 进程名 | 行为 |
| --- | --- | --- |
| Visual Studio 2026 | `devenv.exe` | 标点强制半角；`RCtrl + 标点` 出全角 |
| VS Code（含 Insiders） | `Code.exe`、`Code - Insiders.exe` | 同上 |
| Keil uVision 5（MDK-ARM） | `UV4.exe` | 同上 |

**作用域只有这几个进程。**浏览器、Word、微信、记事本里完全不受影响，该出什么还是什么。要加别的编辑器（JetBrains、Sublime、Vim…），改 `PunctGuard.ini` 的 `Processes=` 一行即可。

---

## 1. 它是怎么做到的

不依赖任何输入法设置，也不碰 VS / Keil 本身。

1. 常驻一个小托盘程序，装一个 Windows 全局低级键盘钩子（`WH_KEYBOARD_LL`）。
2. 每次按键先看**前台窗口属于哪个进程**。不在白名单里就原样放行，什么都不做。
3. 是白名单进程之一，且按下的键在标点表里，就**把原始按键吃掉**（输入法因此永远看不到它，也就没法把它变成全角）。
4. 再用 `SendInput(KEYEVENTF_UNICODE)` 把想要的字符**直接注入**编辑器：
   - 没按修饰键 → 注入半角 ASCII；
   - 按着修饰键 → 注入对应的全角字符。

字母、数字、空格、回车、方向键、`Ctrl+C` 这类快捷键一律放行，只管标点。

## 2. 为什么不用现成的方案

| 方案 | 能做到吗 | 差在哪 |
| --- | --- | --- |
| 输入法自带的「中文时使用英文标点」 | 一半 | 一开就是**整机全局**生效，写中文文档、聊天时想打全角又得手动切回来；部分输入法切换后还会影响候选词行为 |
| AutoHotkey 脚本 | 能 | 规则要自己写、自己维护；按进程判断 + 组字避让 + 托盘配置这一套写下来也不短 |
| PowerToys 键盘管理器 | 不能 | 只能做「键 → 键」映射，不能注入任意 Unicode 字符，也就做不到「同一个键两种输出」 |
| **PunctGuard** | 能 | 只对白名单进程生效；同一个键两套输出；输入法组字时自动避让 |

核心差别一句话：**作用域是进程，不是整机**。在编辑器里写代码时标点是半角，切到浏览器写文档时该全角就全角，不用来回切输入法状态。

## 3. 文件说明

| 文件 | 作用 |
| --- | --- |
| `src\PunctGuard.cs` | 全部源码，单文件，约 1400 行，无第三方依赖 |
| `PunctGuard.ini.example` | 默认配置模板。首次运行 exe 时自动按它生成 `PunctGuard.ini` |
| `build.cmd` | 编译脚本，用系统自带 `csc.exe`，不需要 VS SDK 或 .NET SDK |
| `docs\preview.svg` | README 顶部的效果示意图 |
| `LICENSE` | MIT |
| `PunctGuard.exe` | **不在仓库里**。请到 [Releases](https://github.com/liangweichuan/PunctGuard/releases) 下载，或自己跑 `build.cmd` 编一个 |
| `PunctGuard.ini`、`PunctGuard.log`、`PunctGuard.selftest.txt` | 本机运行时生成，已加入 `.gitignore` |

运行环境：Windows 10/11，只要有 .NET Framework 4.x（系统自带，不用另装）。

自己编译：

```cmd
build.cmd
```

## 4. 怎么用

1. 双击 `PunctGuard.exe`，右下角托盘出现蓝色圆形图标。
2. 打开 Visual Studio 2026、VS Code 或 Keil uVision 5，正常敲代码：
   - 打 `,` → 出来 `,`
   - 按住右 Ctrl 打 `,` → 出来 `，`
3. 想让它开机自启：右键托盘图标 → 勾上「开机自动启动」。

托盘图标的右键菜单：

- **启用（强制英文标点）** —— 总开关，双击托盘图标也能快速切换
- **中文标点修饰键** —— 右Ctrl / Ctrl / Ctrl+Alt / Alt / Shift / None
- **重新加载配置** —— 改完 `PunctGuard.ini` 点这个，不用重启
- **编辑配置文件…** / **打开程序所在文件夹**
- **开机自动启动**
- **运行自检…** —— 弹出测试窗口自动验证一遍，结果用记事本打开
- **关于 / 使用说明** / **退出**

## 5. 配置说明（`PunctGuard.ini`）

首次运行会在 exe 同目录生成。默认内容：

```ini
Enabled=1              # 总开关
Processes=devenv.exe,UV4.exe,Code.exe,Code - Insiders.exe   # 对哪些进程生效，逗号分隔
Modifier=RCtrl         # 中文标点要按住的修饰键（默认右 Ctrl）
StartWithWindows=0     # 开机自启
SkipWhileComposing=1   # 输入法正在选拼音候选时不插手
Log=0                  # 写调试日志
```

**`Modifier` 可选值：**

| 值 | 含义 |
| --- | --- |
| `RCtrl` | **默认值**。只有右侧 Ctrl 触发，左手边所有 `Ctrl+…` 快捷键原封不动 |
| `Ctrl` | 普通 Ctrl。会占用 `Ctrl+]`（VS「转到匹配括号」）、`Ctrl+/`（VS Code 切换注释）等 |
| `CtrlAlt` | Ctrl+Alt，几乎不会和编辑器冲突 |
| `Alt` / `Shift` | 用 Alt / Shift |
| `None` | 永不输出全角，只做「强制半角」 |

### 各编辑器会撞哪些快捷键

这是这个工具唯一的代价：**按住修饰键打标点时，那几个组合会被它吃掉**，编辑器原本的绑定就失效了。三个编辑器的撞车情况不一样：

| 编辑器 | 会撞上的常用快捷键 | 建议 |
| --- | --- | --- |
| **VS Code** | `Ctrl+/` 切换注释、`Ctrl+,` 打开设置、Ctrl+反引号 打开终端、Ctrl+反斜杠 分屏、`Ctrl+[` / `Ctrl+]` 缩进 | 默认 RCtrl，安全；**不要改成 Ctrl** |
| **Visual Studio 2026** | `Ctrl+]` 转到匹配括号 | 默认 RCtrl，安全 |
| **Keil uVision 5** | 基本没有（它的快捷键以字母和 F 键为主） | Ctrl 也能用 |

默认值已经是 `RCtrl`（右 Ctrl），左手边所有 `Ctrl+…` 快捷键不受影响，想要中文标点就用右 Ctrl 打，一般不用改。

如果你手动设成了 `Ctrl`，上面那几个组合就会被吃掉；改回来的办法：托盘图标右键 →「中文标点修饰键」→ `RCtrl`，或直接改 ini 里的 `Modifier`。

### 自定义全角字符

文件末尾的 `[FullWidth]` 段可以任意改，格式是「一个半角字符 = 全角结果」：

```ini
[FullWidth]
,=，
.=。
<=《
>=》
"=“
"=”
```

- 同一行写两次 = 依次轮换（引号就是这么成对的：`“`、`”` 交替）。
- **删掉某一行，那个键就永远输出半角。**
- 想加自己的（比如全角括号 `「」`），照着加一行就行。

## 6. 自检

右键托盘图标 → **运行自检…**，或者直接命令行执行：

```cmd
PunctGuard.exe --selftest
```

它会检查：`INPUT` 结构体尺寸、标点映射表、键盘钩子能否安装，然后在真实桌面上弹出测试窗口自动敲一遍按键，比对输出。报告写在 `PunctGuard.selftest.txt`。

另有 `PunctGuard.exe --dump` 可以打印完整的标点映射表。

## 7. 常见问题

**Q：按了逗号，出来的还是全角。**
按顺序查四件事：① 前台窗口的进程名是否在白名单里（任务管理器「详细信息」页能看到）；② 你是不是还在按**左** Ctrl，默认只有右 Ctrl 触发；③ 是不是正在用输入法选候选词，`SkipWhileComposing=1` 时本工具会让路；④ 编辑器是不是以管理员身份运行——那样本工具也得提权。

**Q：全角打不出来，只会强制半角。**
`Modifier` 被设成 `None` 了。改成 `RCtrl`，然后「重新加载配置」。

**Q：会影响其他软件吗？**
不会。钩子虽然全局安装，但判定「前台进程不在白名单」时直接放行，不做任何处理。

**Q：会不会记录我输入的内容？**
不会。默认不写日志；就算把 `Log=1` 打开，记录的也只有「进程名 + 虚拟键码 + 替换成的标点」，字母、数字、密码这些根本不会走到记录逻辑。详见[隐私](#9-隐私)。

**Q：能支持 JetBrains / Sublime / 记事本吗？**
能，把进程名加进 `Processes=` 就行。默认不加是有意为之——这个工具的定位是「只在写代码的地方管事」。

**Q：会和 AutoHotkey 之类的工具打架吗？**
两个键盘钩子可以共存，但谁先返回「吃掉」谁生效，行为会变得难以预测。建议只保留一个。

**Q：远程桌面下能用吗？**
钩子是系统级的，不区分会话；RDP 里也能用，但在**被控端**生效，不是在你本地那台机器上。

## 8. 已知限制 / 排错

- **编辑器以管理员身份运行**时，本工具也必须以管理员身份运行，否则 Windows 的 UIPI 会拦住字符注入。正常情况下用不到。
- **`Ctrl+]` 冲突**：VS 默认把 `Ctrl+]` 绑给了「转到匹配括号」。想要它还能用，就把 `Modifier` 改成 `RCtrl`（默认已是）或 `CtrlAlt`。
- **输入法组字时**（正在选拼音候选）本工具会让路，避免抢掉候选翻页键。
- 钩子只管「按下」标点的那一下；如果某个编辑器插件硬编码监听按键事件而不是字符输入，可能会受影响，属于极少数情况。
- 如果某个标点行为不对：把 `Log=1` 打开，复现一次，看 `PunctGuard.log` 里记的是不是你要的字符。

### 杀软报「键盘记录器」

本程序装的是全局键盘低级钩子（`WH_KEYBOARD_LL`），这是杀软的高危行为特征，360 / 火绒 / Defender 有可能报毒或静默拦截。想核实的话：

- 全部行为都在 `src\PunctGuard.cs` 里：钩子只读按键、只往白名单进程注入字符、不联网、不改注册表（除了「开机自启」那一项）。
- 最稳的做法是自己编：双击 `build.cmd`，用你亲手编出来的 exe。

## 9. 隐私

这一节写给所有不放心装键盘钩子的人，每条都能对着源码核：

| 项目 | 实际情况 |
| --- | --- |
| 网络 | **完全没有网络代码**。源码里 `System.Net`、`HttpClient`、`Socket` 零命中；不联网、无遥测、无更新检查 |
| 按键 | 只处理白名单进程里的标点键；字母、数字、功能键、组合键全部原样放行。不缓存、不汇总、不外发 |
| 日志 | 默认关闭（`Log=0`）。开启后只记录「进程名 + 虚拟键码 + 替换成的标点字符」，纯本机文本文件 |
| 注册表 | 只写 `HKCU\Software\Microsoft\Windows\CurrentVersion\Run` 下的一个值，且只在你勾选「开机自动启动」时写 |
| 其他文件 | 只在 exe 同目录读写 `PunctGuard.ini` / `.log` / `.selftest.txt` 三个文件 |

## 10. 卸载

1. 托盘图标右键 → 取消勾选「开机自动启动」。
2. 右键 → 退出。
3. 删除整个文件夹即可（不写注册表其他地方、不留后台服务）。

---

## 许可证

[MIT](LICENSE) © 2026 liangweichuan

有 bug 或想加编辑器支持，直接开 issue。
