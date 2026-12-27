# 篝火

给真实生活加上自动存档。你去打游戏、离开座位、锁屏或关机时，它记下你正做到哪；回来时告诉你刚才在干什么、你不在时哪些东西变了，点一下就能接着做。

黑暗之魂风格界面，Windows 托盘程序，单个 exe，不联网。

![主窗口、归来卡片、存档窗口和存档横幅](docs/preview.png)

## 它做什么

- **自动存档**：开游戏、离开、锁屏、睡眠、关机前，记下手头在做的事和停在哪个窗口。
- **前情提要**：回来时右下角弹出卡片，不抢焦点。
- **恢复整个桌面**：关机或断电后，把当时开着的窗口重新打开，放回原来的位置。
- **顺便保存文件**：手动存档时，把 VS Code、WPS、记事本、Unity 等程序里没保存的文件一起存上。可以逐个取消，没起过文件名的不动。
- **AI 干完了什么**（默认关闭）：列出哪些 Claude Code、Codex 会话做完了、哪些在等你回答。
- **找回具体网页**（默认关闭）：窗口关了，也能按标题从浏览器历史里找回那一页。
- **搜索**：搜存档，也搜看过的每个窗口标题。

| 快捷键 | 作用 |
|---|---|
| `Ctrl+Alt+F5` | 存档，给回来的自己留句话；也可以存档后关机或休眠 |
| `Ctrl+Alt+F9` | 读取最近的存档 |

## 编译

需要 Windows 10 或更新版本、Visual Studio 2022 Community，以及 .NET Framework 4.7.1 目标包。没有其他依赖。

```powershell
powershell -ExecutionPolicy Bypass -File source\build.ps1
```

生成的 `篝火.exe` 在仓库根目录。编译器和目标包的路径写在 `source/build.ps1` 开头，装在别处的话改那里。

## 测试

```powershell
powershell -ExecutionPolicy Bypass -File source\build.ps1 -Test -Out "$env:TEMP\bonfire-tests.exe"
& "$env:TEMP\bonfire-tests.exe" "$env:TEMP\bonfire-tests" --render
```

- `--render` 把每个窗口渲染成图片。
- `--local` 另外检查读取本机环境的部分，不开窗口。结果取决于这台电脑上装了什么。
- `--system` 会短暂打开几个窗口。

## 隐私

- 数据只存在 `%USERPROFILE%\.bonfire`，程序没有任何联网代码。
- 不记录键盘输入、聊天内容和对象、无痕窗口、密码管理器。
- 不装键鼠钩子，不注入，不打开已识别的游戏进程；有游戏在运行时不截图。
- 读取 AI 会话记录和浏览器历史，都要你先打开开关。

## 已知限制

- 普通关机后恢复的是窗口和文件，恢复不了没保存的内容和正在运行的程序。想要一模一样，请用休眠。
- 存 VS Code 的文件时，它的窗口会短暂切到前面。
- Unity、Visual Studio 和微软 Office 的保存功能已经写好，但还没实测。

## 代码结构

| 文件 | 内容 |
|---|---|
| `Engine.cs` | 判断在干活、在玩还是离开了，决定何时存档、何时提醒 |
| `Recorder.cs`、`Store.cs` | 采样、存档和历史的读写 |
| `Classifier.cs` | 认出工作、游戏和聊天程序，清理窗口标题 |
| `Desk.cs`、`Resolver.cs` | 记录和恢复整个桌面，重新打开文件与窗口 |
| `Unsaved.cs` | 找出并保存其他程序里没保存的文件 |
| `Agents.cs`、`Pages.cs` | AI 会话进度、网页找回 |
| `Souls.cs`、`Ui.cs`、`Theme.xaml` | 界面：石纹、边框、篝火都是代码画的，没有图片素材 |

界面是致敬《黑暗之魂》的个人作品，与 FromSoftware、万代南梦宫无关，没有使用游戏素材。

## 许可证

[MIT](LICENSE)。可以自由使用、修改和再发布，保留署名和许可证声明即可。
