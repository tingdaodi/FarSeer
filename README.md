<img src="docs/icon.png" alt="FarSeer 图标" width="96">

# FarSeer 先知

**魔兽争霸3 单机改键与画面助手**

给《魔兽争霸3：冰封王座》单机和本地 RPG 地图用的 Windows 小工具：改键、智能施法、调视野高度、修正宽屏拉伸、开全图，集中在一个窗口里设置。

*A small open-source hotkey and display helper for single-player Warcraft III: The Frozen Throne on Windows.*

![FarSeer V4.0 主界面](docs/screenshot.png)

*V4.0 的键位页。习惯单页界面的，可以用 [V3.16](#版本选择)。*

> [!WARNING]
> **仅供单机和本地游戏使用，请勿用于联机对战。**
> 视野高度、宽屏修正、开全图和修复文字重叠会修改运行中的游戏内存，可能违反游戏的用户协议。请自行判断，风险自负。

## 版本选择

| 版本 | 适合 | 界面 |
|---|---|---|
| [**V4.0**](https://github.com/tingdaodi/FarSeer/releases/tag/v4.0.0) | **推荐多数人使用**：全新界面、键盘预览和小窗口 | 左侧导航，卡片和开关 |
| [**V3.17**](https://github.com/tingdaodi/FarSeer/releases/tag/v3.17.0) | 想用方案直达键和一键自检，习惯传统样式 | 顶部标签，分为四页 |
| [**V3.16.1**](https://github.com/tingdaodi/FarSeer/releases/tag/v3.16.1) | 习惯单页界面，想要用得最久的稳定版 | 单页，所有设置在一个窗口里 |

- 版本号带 `alpha`、`beta`、`rc` 的是预发布版，可以使用，但可能还有问题，见[版本规范](docs/versioning.md)。
- 各版本的设置通用，可以随时更换。V3.16 不认识直达键，在 V3.16 里保存设置后，直达键要重新设。
- 还在用 V3.16.0 的，建议换成 V3.16.1：修复了全屏游戏最小化后的几秒内，按键被误拦的问题。
- 本页和使用说明按 V4.0 编写。使用旧版时，请看 [V3.16 的说明](https://github.com/tingdaodi/FarSeer/blob/v3.16.1/docs/usage.md)或 [V3.17 的说明](https://github.com/tingdaodi/FarSeer/blob/v3.17.0/docs/usage.md)。
- 更早的版本以 V3.16 的界面为准，各版变化见[更新日志](CHANGELOG.md)。

### 小窗口

不想一直开着主窗口时，可以切到小窗口：看改键状态、切换方案、启动游戏、开启或暂停改键。有先知之眼、光条、白瓷、星环四种风格，小、中、大三种尺寸。

![V4.0 小窗口的四种风格](docs/screenshots/v4.0-mini.png)

左键点托盘图标，或者点主窗口左下角的卡片打开，用法见[使用说明](docs/usage.md#小窗口)。游戏全屏时小窗口多半会被盖住，更适合窗口模式或第二块显示器。

### 更多截图

<details>
<summary><b>V3.16 界面截图</b></summary>

![V3.16 界面](docs/screenshots/v3.16.png)

</details>

<details>
<summary><b>V3.17 界面截图</b></summary>

![V3.17 界面](docs/screenshots/v3.17-keys.png)

</details>

<details>
<summary><b>V4.0 更多截图</b></summary>

**外观**

![V4.0 外观页](docs/screenshots/v4.0-look.png)

**键盘预览**

![V4.0 键盘预览](docs/screenshots/v4.0-keyboard.png)

**画面**

![V4.0 画面页](docs/screenshots/v4.0-display.png)

**功能**

![V4.0 功能页](docs/screenshots/v4.0-options.png)

**工具**

![V4.0 工具页](docs/screenshots/v4.0-tools.png)

</details>

## 为什么做这个工具

网上的改键工具大多不公开源码，很难确认有没有夹带木马。FarSeer 的做法是：

- **源码公开，可以自己编译**：只用 Windows 自带的编译器，不依赖第三方库。
- **不联网**，不装驱动，不开机自启，不注入 DLL，不改动原有的游戏文件（更换字体时会新增两个文件，恢复时删除）。
- **只改游戏自己的注册表设置**：常显血条、分辨率，以及更换字体时的加载开关，都只在你修改这些设置时写入，详见[使用说明](docs/usage.md#工具会改动什么)。
- **不记录按键内容**，设置以明文保存在程序旁的 `config.json`。
- **修改内存的功能默认关闭**，写入前核对游戏版本，关闭工具时还原（扩大的字库缓存保留到退出游戏）。

## 功能

| 功能 | 说明 |
|---|---|
| 改键 | 技能栏 12 格、包裹栏 6 格都能改，画面里的鼠标指针不会跳动 |
| 智能施法 | 按一下键，直接对鼠标位置施放，每格单独开关 |
| 多套方案 | 每张地图存一套键位，游戏里可以轮流切换或按直达键切换，也能改名、导入导出 |
| 键盘预览 | 一张键盘图，标出每个键的用途、冲突和空着的键，改键位时跟着变 |
| 小窗口 | 代替主窗口的小面板，能看状态、切方案、启动游戏、开启或暂停改键，默认固定在最前面 |
| 视野高度 | 建议启动游戏前在窗口里设好；也可以开启 `Ctrl` + 滚轮，在游戏里微调 |
| 宽屏修正 | 战场和人物不再被横向拉宽 |
| 开全图 | 新开的单人地图开局就是全图，不用输入秘籍 |
| 修复文字重叠 | 修正游戏自身的错误，物品说明等文字不再叠在一起，也不会变成别的字 |
| 更换字体 | 把游戏里的中文换成电脑上已安装的字体，先检查再使用，可以一键恢复 |
| 一键自检 | 功能没生效时逐项检查，并说明该怎么办 |
| 更换图标 | 内置 5 款，在“外观”页点一下立即更换 |
| 其他 | 启动游戏、分辨率、常显血条、屏蔽 Win 键、鼠标锁定在游戏画面内 |

## 快速开始

### 环境要求

- 64 位 Windows，需要 .NET Framework 4.x（Windows 10 和 11 自带）
- 自备《魔兽争霸3：冰封王座》

### 下载

> [!IMPORTANT]
> 唯一的官方发布地址是本仓库的 [Releases](https://github.com/tingdaodi/FarSeer/releases)。网盘、论坛、群文件等其他来源，以及他人修改的版本，都不是本项目发布的，请勿当作官方版本使用。

到 [Releases](https://github.com/tingdaodi/FarSeer/releases) 下载 `FarSeer.exe`（选哪一版见[版本选择](#版本选择)），放进一个单独的文件夹就能用，不需要安装。设置会保存在同一个文件夹的 `config.json` 里。

不要直接在“下载”文件夹里运行，以免加载到混在里面的恶意文件。几个人共用电脑时，请放在别人不能写入的地方，例如自己的“文档”文件夹；D 盘根目录下新建的文件夹，默认往往谁都能改。

程序没有数字签名，Windows 或杀毒软件可能会提示风险。运行前可以核对校验值，和发布页上的 SHA-256 一致，说明文件没有被改过：

```powershell
Get-FileHash .\FarSeer.exe -Algorithm SHA256
```

从 V3.16 起，源码每次提交都会在 GitHub 上[自动编译和测试](https://github.com/tingdaodi/FarSeer/actions)，运行结果里有当次程序的 SHA-256。如果发布页注明程序来自自动构建，还可以用 [GitHub CLI](https://cli.github.com/) 确认它确实由这份源码编译而来：

```powershell
gh attestation verify .\FarSeer.exe --repo tingdaodi/FarSeer
```

不放心的话，也可以按下面的方法自己编译。自己编译的程序校验值每次都不同，这是编译器的特点，不是文件有问题。

### 自己编译

1. 下载源码：点仓库页面的 **Code → Download ZIP** 并解压，或者用 git：

   ```powershell
   git clone https://github.com/tingdaodi/FarSeer.git
   ```

2. 在项目目录打开 PowerShell，运行：

   ```powershell
   powershell -ExecutionPolicy Bypass -File .\build.ps1
   ```

程序会生成在 `bin\FarSeer.exe`。

### 第一次使用

1. 运行 `FarSeer.exe`（自己编译的在 `bin` 文件夹里），改好键位，打开需要的功能，点“保存并应用”。
2. 点“启动游戏”。没有自动找到游戏时，先点“选择游戏目录”。
3. 进入地图后按 `Home` 开启改键，再按一次暂停。需要打字时请先暂停。
4. 如果按键点错了格子，用“工具”页的“校准格子位置”校准一次，步骤见[使用说明](docs/usage.md#校准格子位置)。

### 升级和卸载

**升级**：退出旧版（右键托盘图标），用新的 `FarSeer.exe` 覆盖旧文件，原来的设置和方案会保留。

**卸载**：

1. 换过字体或分辨率、又想改回去的，先退出游戏，在“画面”页点“更换”和“修改”，分别选“恢复原来的字体”和“恢复原来的分辨率”。常显血条在“功能”页开关。直接删除工具的话，这些设置会保持改过的样子。
2. 退出工具，删除它所在的文件夹。想保留键位，先导出方案，或者留下 `config.json`。

### 常用热键

| 热键 | 作用 |
|---|---|
| `Home` | 开启或暂停改键 |
| `Ctrl` + 滚轮 | 调节视野高度（默认关闭，需打开“视野高度”和“游戏里用 Ctrl+滚轮调节”） |
| `Ctrl+Home` | 切换到下一套方案 |
| `Ctrl+End` | 输入全图秘籍，用于正在玩的这一局 |
| `Ctrl+[` / `Ctrl+]` | 显示友军 / 敌军血条 |

除滚轮外都可以在窗口里修改。默认键位和每项功能的细节见[使用说明](docs/usage.md)。

## 支持的游戏版本

| 版本 | 改键等功能 | 视野高度、宽屏修正、开全图、修复文字重叠 |
|---|---|---|
| 1.27a | ✅ 已在游戏中测试 | ✅ 已在游戏中测试 |
| 1.24e | 应可使用，未在游戏中测试 | 已适配，未在游戏中测试 |
| 其他版本（包括 1.26a） | 应可使用，未测试 | ❌ 不支持，不会写入游戏 |

更换字体只支持简体中文版：1.27a 已在游戏中测试；1.24e 的程序里有同样的加载方式，但未在游戏中测试。

工具目前只在 Windows 11 上测试过。

## 常见问题

功能没生效时，先点“工具”页的“一键自检”，它会逐项检查并说明该怎么办。

<details>
<summary><b>按键没有反应</b></summary>

先按 `Home` 开启改键，开启时会响一声高音。改键暂停时按了绑定的键，会响两声低音提醒。

</details>

<details>
<summary><b>视野高度、宽屏修正、开全图或修复文字重叠没有生效</b></summary>

请用工具里的“启动游戏”进入。如果游戏已经用别的方式打开，点“以管理员身份重启”，游戏不用重开。
是否成功，看“画面”页上方的状态文字。开全图只对之后新开的地图有效。

</details>

<details>
<summary><b>游戏里的文字重叠，或者变成别的字</b></summary>

这是游戏自身的错误：字库缓存太小，存满后新字会占用旧字的格子，于是文字叠在一起，或者显示成别的字。4K 分辨率下更容易出现。

在“画面”页打开“修复文字重叠和错字”并保存，再用“启动游戏”进入。必须用“启动游戏”，因为扩大缓存要赶在游戏创建字体之前。
详细原因见[使用说明](docs/usage.md#文字重叠)。

</details>

<details>
<summary><b>换了字体没有变化，或者文字仍然重叠</b></summary>

更换字体要完全退出游戏再启动才生效。有些 RPG 地图自带字体，在这些地图里仍显示地图自己的字体。
文字重叠和用哪种字体无关，换字体解决不了，请看上一条。推荐的字体见[使用说明](docs/usage.md#更换字体)。

</details>

<details>
<summary><b>杀毒软件报警</b></summary>

工具会使用键盘钩子、模拟按键和修改游戏内存，容易被误报。遇到报警时：

1. 先按[下载](#下载)一节核对 SHA-256。和发布页不一致就不要运行，删掉后从 Releases 重新下载。
2. 一致但仍报警，请[提交 Issue](https://github.com/tingdaodi/FarSeer/issues)，写明杀毒软件的名称、报毒名和 FarSeer 的版本。
3. 不放心的话，可以先看源码再自己编译。

不建议为了运行本工具而关闭杀毒软件。

</details>

## 获取帮助

遇到问题或有建议，请[提交 Issue](https://github.com/tingdaodi/FarSeer/issues)，并写明：

- 地图名
- 做了什么，结果和预期有什么不同
- 在“工具”页复制“诊断信息”得到的内容（已包含工具、游戏和 Windows 的版本），提交前请自己先看一遍
- 程序旁有 `error.log` 时，也请附上，同样先看一遍

### 安全问题

发现安全漏洞时，请不要在公开的 Issue 里写细节，以免修复之前被人利用。请到仓库的 [Security](https://github.com/tingdaodi/FarSeer/security) 页面，点“Report a vulnerability”私下报告。如果看不到这个按钮，请提交一个不含细节的 Issue，说明需要私下联系。

## 参与开发

欢迎提交 Issue 和 Pull Request。改动较大时，请先开 Issue 讨论。提交前请运行测试：

```powershell
powershell -ExecutionPolicy Bypass -File .\build.ps1 -Test
```

改动了按键或鼠标相关的代码，请把 `-Test` 换成 `-E2E` 再运行一次。它会弹出测试窗口并模拟按键，运行期间不要动键盘和鼠标。

本项目不接受联机作弊、绕过反作弊、注入 DLL 或联网上传数据的功能。

代码结构和实现原理见[使用说明](docs/usage.md#代码结构)，版本号和发布步骤见[版本规范](docs/versioning.md)。

## 维护者

由 [@tingdaodi](https://github.com/tingdaodi) 维护。

## 许可证

本项目使用 [MIT 许可证](LICENSE)。

本项目是玩家自制的非官方工具，与暴雪娱乐（Blizzard Entertainment）无关，也未获其认可或赞助。Warcraft、魔兽争霸等名称和商标归其各自所有者所有。项目不包含任何游戏文件。
