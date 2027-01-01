<img src="docs/icon.png" alt="FarSeer 图标" width="96">

# FarSeer 先知

**魔兽争霸3 单机改键与画面助手**

给《魔兽争霸3：冰封王座》单机和本地 RPG 地图用的 Windows 小工具：改键、智能施法、调视野高度、修正宽屏拉伸、开全图，集中在一个窗口里设置。

*A small open-source hotkey and display helper for single-player Warcraft III: The Frozen Throne on Windows.*

![FarSeer 主界面](docs/screenshot.png)

> [!WARNING]
> **仅供单机和本地游戏使用，请勿用于联机对战。**
> 视野高度、宽屏修正和开全图会修改运行中的游戏内存，可能违反游戏的用户协议。请自行判断，风险自负。

## 为什么做这个工具

网上的改键工具大多不公开源码，很难确认有没有夹带木马。FarSeer 的做法是：

- **源码公开，可以自己编译**：只用 Windows 自带的编译器，不依赖第三方库。
- **不联网**，不装驱动，不开机自启，不注入 DLL，不改游戏文件。
- **不记录按键内容**，设置以明文保存在程序旁的 `config.json`。
- **修改内存的功能默认关闭**，写入前核对游戏版本，关闭工具时还原。

## 功能

| 功能 | 说明 |
|---|---|
| 改键 | 技能栏 12 格、包裹栏 6 格都能改，画面里的鼠标指针不会跳动 |
| 智能施法 | 按一下键，直接对鼠标位置施放，每格单独开关 |
| 多套方案 | 每张地图存一套键位，游戏里可切换，也能导入导出 |
| 视野高度 | 建议启动游戏前在窗口里设好；游戏里也可以按住 `Ctrl` 滚动滚轮微调 |
| 宽屏修正 | 战场和人物不再被横向拉宽 |
| 开全图 | 新开的单人地图开局就是全图，不用输入秘籍 |
| 更换图标 | 内置 5 款，点一下立即更换 |
| 其他 | 启动游戏、分辨率、常显血条、屏蔽 Win 键、鼠标锁定在游戏画面内 |

## 快速开始

### 环境要求

- 64 位 Windows，需要 .NET Framework 4.x（Windows 10 和 11 自带）
- 自备《魔兽争霸3：冰封王座》

### 下载

到 [Releases](https://github.com/tingdaodi/FarSeer/releases) 下载 `FarSeer.exe`，放进一个单独的文件夹就能用，不需要安装。设置会保存在同一个文件夹的 `config.json` 里。

程序没有数字签名，Windows 或杀毒软件可能会提示风险。运行前可以核对校验值，和发布页上的 SHA-256 一致，说明文件没有被改过：

```powershell
Get-FileHash .\FarSeer.exe -Algorithm SHA256
```

不放心的话，也可以按下面的方法自己编译。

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

1. 运行 `FarSeer.exe`（自己编译的在 `bin` 文件夹里），改好键位，勾选需要的功能，点“保存并应用”。
2. 点“启动游戏”。没有自动找到游戏时，先点“选择游戏目录”。
3. 进入地图后按 `Home` 开启改键，再按一次暂停。需要打字时请先暂停。
4. 如果按键点错了格子，用“校准技能栏位置”校准一次，步骤见[使用说明](docs/usage.md#校准技能栏位置)。

### 常用热键

| 热键 | 作用 |
|---|---|
| `Home` | 开启或暂停改键 |
| `Ctrl` + 滚轮 | 调节视野高度（需先勾选“视野高度”） |
| `Ctrl+Home` | 切换到下一套方案 |
| `Ctrl+End` | 输入全图秘籍，用于正在玩的这一局 |
| `Ctrl+[` / `Ctrl+]` | 显示友军 / 敌军血条 |

除滚轮外都可以在窗口里修改。默认键位和每项功能的细节见[使用说明](docs/usage.md)。

## 支持的游戏版本

| 版本 | 改键等功能 | 视野高度、宽屏修正、开全图 |
|---|---|---|
| 1.27a | ✅ 已在游戏中测试 | ✅ 已在游戏中测试 |
| 1.24e | 应可使用，未在游戏中测试 | 已适配，未在游戏中测试 |
| 其他版本（包括 1.26a） | 应可使用，未测试 | ❌ 不支持，不会写入游戏 |

工具目前只在 Windows 11 上测试过。

## 常见问题

<details>
<summary><b>按键没有反应</b></summary>

先按 `Home` 开启改键，开启时会响一声高音。改键暂停时按了绑定的键，会响两声低音提醒。

</details>

<details>
<summary><b>视野高度、宽屏修正或开全图没有生效</b></summary>

请用工具里的“启动游戏”进入。如果游戏已经用别的方式打开，点“以管理员身份重启”，游戏不用重开。
是否成功，看“画面”一栏右侧的文字。开全图只对之后新开的地图有效。

</details>

<details>
<summary><b>用滚轮调整视野后，游戏里的文字重叠</b></summary>

这是游戏自身的文字缓存太小造成的：缓存满了以后，新字会盖住旧字，看起来就像两个字叠在一起，4K 分辨率下更容易出现。

**建议在启动游戏前就把视野高度设好**，进入游戏后尽量不要反复用滚轮调整。已经出现重叠时，存档后重新启动游戏即可恢复。
详细原因见[使用说明](docs/usage.md#滚轮调整视野后文字重叠)。

</details>

<details>
<summary><b>杀毒软件报警</b></summary>

工具会使用键盘钩子、模拟按键和修改游戏内存，容易被误报。不放心的话，可以先看源码再自己编译。

</details>

## 获取帮助

遇到问题或有建议，请[提交 Issue](https://github.com/tingdaodi/FarSeer/issues)，并写明：

- 游戏版本、地图名和 Windows 版本
- 做了什么，结果和预期有什么不同
- 点“复制诊断信息”得到的内容，提交前请自己先看一遍

## 参与开发

欢迎提交 Issue 和 Pull Request。改动较大时，请先开 Issue 讨论。提交前请运行测试：

```powershell
powershell -ExecutionPolicy Bypass -File .\build.ps1 -Test
```

改动了按键或鼠标相关的代码，请把 `-Test` 换成 `-E2E` 再运行一次。它会弹出测试窗口并模拟按键，运行期间不要动键盘和鼠标。

本项目不接受联机作弊、绕过反作弊、注入 DLL 或联网上传数据的功能。

代码结构和实现原理见[使用说明](docs/usage.md#代码结构)。

## 维护者

由 [@tingdaodi](https://github.com/tingdaodi) 维护。

## 许可证

本项目使用 [MIT 许可证](LICENSE)。

本项目是玩家自制的非官方工具，与暴雪娱乐（Blizzard Entertainment）无关，也未获其认可或赞助。Warcraft、魔兽争霸等名称和商标归其各自所有者所有。项目不包含任何游戏文件。
