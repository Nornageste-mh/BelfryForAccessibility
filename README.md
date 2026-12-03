# TheBelfryForAccessibility

**状态：进行中**（0.1.0.4 已发布；设置 / 存读档 / 剧情路径已实机验证，画廊待人工复测）。

本仓库是**专门针对 Steam 游戏《钟塔》（The Belfry，AppID 2373260）** 的屏幕阅读器
辅助补丁 —— 一个游戏内 BepInEx 5 插件，通过 Tolk / NVDA Controller Client /
争渡读屏（ZDSRAPI）/ Windows SAPI 朗读屏幕上的文字。

> ## 🎮 关于本作
>
> | | |
> |---|---|
> | 中文名 | **钟塔** |
> | 英文名 | The Belfry |
> | 开发 / 发行 | **可味玩KawayiPlay** |
> | Steam | [AppID 2373260](https://store.steampowered.com/app/2373260/) |
> | VNDB | [v61157](https://vndb.org/v61157) |
> | 发售 | **2026 年 4 月 1 日** |
> | 试玩版 | 2026 年 1 月 31 日（免费） |
> | 类型 | 短篇视觉小说（Galgame），约 10 万字，**全流程配音** |
> | 引擎 | Unity 2022.3.43f1c1，**Mono** 后端 |
> | 商店特性 | 单人游戏 · 成就（18 项）· 云存档 · 家庭共享 · 完全支持控制器 |
>
> 主角是「韩冬」。剧本共 **3812 行**，其中 **1491 行有配音（39.1%）** ——
> 剩下那 61% 就是本补丁存在的理由。
>
> **这个补丁是玩家自制的第三方工具，与可味玩KawayiPlay 没有任何关系，
> 也没有得到他们的授权或背书。** 游戏的著作权归他们所有，
> 本仓库只发布自己的补丁代码，不含任何游戏资源。
>
> 脚注（哪些是本仓库亲自核实的）：
>
> - **开发商 / 发行商 / 发售日期 / 商店特性**：由项目维护者在 Steam 客户端
>   商店页核实（开发与发行均显示 **可味玩KawayiPlay**，发行日期 **2026 年 4 月 1 日**）
> - **引擎与规模**：本机核实 —— `globalgamemanagers` 头部版本串、
>   `Managed/` 下 127 个托管程序集、以及从 `extracted/` 五张表统计出的行数与配音覆盖
> - **VNDB ID、试玩版日期、字数**：公开资料转述，本仓库未直接核实

---

> ## 致 可味玩KawayiPlay
>
> 我们欠你们一句道歉。
>
> 做这个补丁的过程中，我们反编译了你们的游戏（`Assembly-CSharp.dll`）、
> 解包了 Addressables、把剧本文字提取了出来 —— **这些都没有事先问过你们。**
>
> 技术上这是绕不开的一步：这个游戏把标题菜单的五个图标文字画成了图片
> （TMP 里一个字都没有），选项按钮又按圆环坐标摆放，不反编译就找不到能挂钩子的地方。
> 但**"必要"不等于"可以不打招呼"**。
> 我们做这件事的出发点不是不尊重这部作品，恰恰相反 ——
> 是因为觉得它值得被更多人玩到，才想让读屏玩家也能走完一遍。
>
> 已经做的补救：
>
> - 提取的剧本与反编译的代码**从未进入版本库**，只在本机用于分析，
>   已被 `.gitignore` 排除，也**不随发布包分发**
> - 证据目录 `probe/evidence/` 只收录**不含剧本文本**的材料；
>   含台词的会话日志与游戏截图故意不入库
> - 仓库与发布包**不含任何游戏资源**，只有我们自己的补丁代码和文档
> - 发给玩家的文档里没有任何剧情内容，也没有泄露结局相关的信息
> - **如果你们认为任何部分不妥，请联系我们 —— 我们会立刻调整，或者整体下架**
>
> 也请读到这里、并且用得上这个补丁的玩家：
> **它让你能玩上这款游戏，不是让你不必买这款游戏。请去买一份正版。**
> 这部作品是可味玩KawayiPlay 的。

> ## ⚠️ 郑重警告（请务必阅读）
>
> - 本项目是 **Vibe coding 产物**（AI 辅助生成），**非官方**，
>   与开发兼发行 **可味玩KawayiPlay** **没有任何关系**。
> - **请务必支持正版：本辅助仅面向已在 Steam 购买《钟塔》的玩家。**
>   **强烈要求每一位使用者通过 Steam 购买正版游戏。** 我们坚决反对任何形式的盗版、
>   破解、未授权传播；请勿将本工具用于协助获取或游玩盗版副本。
>   **这个补丁是让你能玩上这款游戏，不是让你不必买它** ——
>   可味玩KawayiPlay 的劳动成果值得被正当地支持。
> - 本项目**不保证可用、不保证稳定**，代码可能存在各种问题（兼容性、稳定性、安全性等），
>   **无任何维护承诺**。使用风险自负，仅供个人学习/研究参考，请勿用于商业或分发牟利。
> - **建议在完全理解代码的前提下再使用**，自行承担一切后果。
> - 本仓库**不包含任何游戏资源**，只发布运行时补丁代码与文档。
> - **如您是 可味玩KawayiPlay 的成员**，或本作的版权方，认为本仓库有任何不妥，
>   请联系我们，我们会立即配合调整或移除。

---

## 说明

本辅助的作用：让使用读屏软件的玩家，也能基本正常地游玩《钟塔》。

- 朗读**没有配音**的剧情文本（旁白、主角「韩冬」的内心、无配音配角），
  有配音的台词**不朗读任何内容（包括角色名）**，只放语音并打断朗读
- 朗读**手书演出**（流程后段那一段手绘过场，44 行，走的是另一套显示通道）
- 朗读选项，并用数字键 `1`-`9` 选择
- 朗读手机聊天消息与表情
- **界面以朗读为主，存读档 / 设置 / 画廊补焦点桥**：标题走游戏自己的焦点；
  存读档、设置、画廊的自动导航不完整，补丁只在面板打开时用游戏自己的
  `Selectable` / `EventSystem` 补全焦点。**交互统一为上下移动控件、
  左右调整滑条**；没有 Tab 导航模式，没有补丁专属的界面操作状态
- **剧情底部按钮按动作朗读**：底部那排纯图标按钮现在念「存档 / 读档 /
  快速存档 / 自动播放 / 快进 / 系统设置 / 历史回顾 / 重放语音」等对应内容，
  不再统一念「按钮」
- **设置项可正常开关**：在「是否自动跳过已读文本」等选项上按回车会切换并
  朗读新值；页签、滑条、底部按钮都可用上下 / 左右操作
- **重读缓冲区只收剧情文本与选项**：菜单焦点、状态提示、表情提示、语音后端切换
  提示都不进缓冲区；有配音的剧情行只收正文、不自动朗读（退格仍可重听）
- **语音后端按可用性自动挑**：Tolk → NVDA → **争渡读屏（ZDSR）** → SAPI；
  运行中可用 `Alt+Shift+F9`（可改）切到下一个当前可用的后端，选择会记进配置文件

第 0 条纪律的逐界面判定与遗留缺陷见
[`docs/交互形态判定.md`](docs/交互形态判定.md)。

游戏版本：Unity 2022.3.43f1c1，**Mono** 后端。面向**通过 Steam 购买的正式版**
（AppID 2373260）。

> 试玩版（AppID 4169180）**理论上**同一套补丁也能用，但**本仓库没有实机验证过**，
> 所以不作承诺。

---

## 安装（仅限正版玩家）

**最快的装法**：到 [Releases](../../releases) 下载 `BelfryA11y-<版本>.zip`，
解压后把里面的东西**整体**拷进游戏根目录（有 `The Belfry.exe` 的那一层），
提示「是否合并/替换」时选**是**。

**没有安装程序** —— 补丁由 BepInEx 在运行时挂载，不修改任何游戏文件，
所以安装就是拷文件。zip 内容就是下文的 `mod\package\`，
其中 `licenses\` 是第三方组件的许可证与声明，**别删**。

想自己构建、或只想往已有的 BepInEx 里加一个插件，看下面。

把 `mod\package\` 里的东西**全部复制进游戏根目录**（有 `The Belfry.exe` 的那一层），
保持目录结构不变。三条容易踩的坑：

- `winhttp.dll`、`doorstop_config.ini`、`.doorstop_version` 必须在**游戏根目录**
- `BepInEx\core\` 里 16 个文件一个都不能少
- `nvdaControllerClient.dll` 放游戏根目录（Mono 查找 DLL 时先看应用目录）

如果已经装过别的 BepInEx 模组，只需要两个文件：
`BelfryA11y.dll` → `BepInEx\plugins\`，`nvdaControllerClient.dll` → 游戏根目录。
**不要**覆盖对方已有的 `winhttp.dll` 和 `BepInEx\core\`。

卸载：删掉游戏目录下的 `winhttp.dll` 即完全失效；连同 `BepInEx\` 一并删掉就彻底干净。
存档在 `%USERPROFILE%\AppData\LocalLow\Kawayi Play\The Belfry\`，不受影响。

详细步骤、按键表、每个配置项的含义见
[`mod/package/安装说明.md`](mod/package/安装说明.md)；
遇到疑问先翻 [`mod/package/常见问题.md`](mod/package/常见问题.md)。

> 再次提醒：请通过 Steam 购买正版《钟塔》后再使用本辅助。

---

## 主要快捷键

| 快捷键 | 功能 |
| --- | --- |
| `1` - `9` | 选择对应编号的选项（剧情选项、手机选项通用） |
| `0` | 限时选择里「立刻沉默」（本作目前没有限时选择，保留备用） |
| `Backspace` | 重读当前这一句 / 当前一批选项 |
| `↑` `↓` `←` `→` | **游戏自己的**界面方向键（补丁不接管） |
| `回车` / `空格` | **游戏自己的**确认 / 推进（补丁不接管） |
| `Esc` / 右键 | **游戏自己的**返回（补丁不接管） |
| `Alt+Shift+F9` | **切换语音后端**（自动 → Tolk → NVDA → 争渡 → SAPI → 自动；不可用的档位会跳过） |

> 这一版删掉了旧的 `Tab` 导航模式。界面操作全部走游戏自己的键盘 / 控制器路径：
> 进入界面后方向键直接可用，回车由游戏自己的 `ISubmitHandler` / `onClick` 处理。
> 补丁只负责把当前焦点念出来。

> `Alt+Shift+F9` 这个默认值是**刻意避开 `F9`** 的：本作 `F9` 是游戏自己的
> 「重放语音」。配置项 `切换语音后端按键` 接受任意 `修饰键+主键` 写法
> （`F9`、`Alt+Shift+F9`、`Ctrl+Alt+F9`），留空即关闭。
>
> **中文 Windows 的输入法 / 输入语言切换默认也是 `Alt+Shift`**，
> 觉得别扭就改成 `Ctrl+Alt+F9`。
>
> 修饰键必须完全匹配：配置成单键 `F9` 时，按住 `Alt` 再按 `F9` **不会触发** ——
> 否则会把游戏自己的键抢走。

**游戏原生占用的键**（模组不会去抢，也不要拿来当重读键）：
`A` 自动、`F` 快进、`S` 快速存档、`D` 快退、`Q` 下一选项、`W` 流程图、
`P` 返回、`N` 下一场景、`B` 返回选项、`V` 收藏语音、`R` 历史、`L` 读档、
`Ctrl` 跳过、`Del` 开关界面、`F1`-`F10` 各项功能、
`空格`/`回车`/小键盘回车 推进、`Esc`/右键 返回。

后四个模组自用的键都可以在配置里改或关掉。

> **争渡读屏（ZDSR）这一档不需要你做任何事**：补丁会**自动找**争渡的安装目录 ——
> 先读 Windows「卸载」登记项里的 `InstallLocation`（`DisplayName` 含「争渡」或
> `zdsr`；HKLM 的两个视图 + HKCU 都枚举），找不到再试
> `%ProgramFiles(x86)%\zdsr\zdsr` 这类默认位置。
> 所以**装在别的盘、装到自定义目录也算数**，不用你来告诉我们它在哪。
>
> 发布包的 `BepInEx\plugins\` 里还带了一份 `ZDSRAPI_x64.dll` / `ZDSRAPI.dll`
> **兜底**（取自打包机上真实的争渡安装目录）。安装目录里那份**永远优先**；
> 包里那份若因争渡升级而过期（`InitTTS` 返回 `1` 版本不匹配），补丁会
> **自动换下一份候选**，不会把你卡住。**把这两个文件删掉即可回到「只读安装目录」**。
> 这两个文件是争渡读屏的产物，未经修改、随这个免费非商业补丁原样再分发，
> 依据是争渡官方 API 文档自己写的那句「直接把 dll 复制到指定的目录调用均可」；
> 完整署名说明见 `CHANGELOG.md` 的 `0.1.0.3` 一节。
>
> 只有 NVDA 那一档需要 `nvdaControllerClient.dll`，那份一直是我们自己带的。
>
> 争渡的 API 权限只随**商业版 / 青春版**提供；公益档下
> `GetSpeakState()` 恒为 `2`（没运行或未授权），此时补丁会**如实判不可用**
> 并继续往下试 SAPI，而不是假装成功。

---

## 已知问题 / 注意事项

- 通过读取游戏运行时信息工作，**游戏更新后可能失效**（补丁点是按游戏内方法名挂的）
- 标题画面的五个菜单图标（开始游戏 / 读取存档 / 画廊 / 系统设置 / 退出游戏）
  文字**画在图片上**，读屏永远拿不到。补丁按画面上可见的美术字做中文映射，
  见 `UiNarrator.NameAlias`；原始对象名只进诊断日志，不当朗读标签
- 社交链接条（Steam / 小黑盒 / Bilibili）**仍由游戏自己的焦点链决定**：
  补丁不扫屏、不维护排除名单；走到它就念它，走不到就不念
- 未覆盖所有界面与交互，下列内容还没做：CG / Spine 立绘的口述影像、
  视频口述影像、成就弹出提示
- **剧情选项的数字键是朗读侧补全**：选项按钮散在画面上，游戏自己的焦点链
  未必能定位到某一项。这是当前唯一保留的「补丁按键」，已在
  `docs/交互形态判定.md` 第 5 节登记为遗留缺陷
- **0.1.0.4 独立测试中的存读档覆盖确认**：用合成回车在已有存档的槽位上确认时，
  覆盖确认框可能被同一次按键直接确认；人工测试请重点复测「确认框是否停留」。
  详见 [`docs/交互形态判定.md`](docs/交互形态判定.md) 第 6 节
- 语音朗读依赖所选后端（Tolk / NVDA / 争渡 / SAPI），中文需要中文语音；
  争渡那一档还需要争渡本身带 API 权限（商业版 / 青春版）
- **尚未验证的三件事**：玩家在游戏里听到的到底是不是争渡自己的声音
  （读屏自己也会出声，旁观者无法从音频上区分）；实机按
  `Alt+Shift+F9` 这种**修饰键组合**（解析器层面已覆盖，游戏内只按过单键 `F9`）；
  以及**本作没有用 0.1.0.4 跑过** —— 纯键盘全流程、焦点朗读、存读档槽位
  都是静态检查 + 探针推断，**没有实机复测**
- 点显器（盲文）输出**尚未接入**：`Zdsr.cs` 里有接口，但没接到朗读通路上，
  开发机上没有点显器可验证

---

## 构建

```powershell
cd mod
.\build.ps1
```

会自动复用/下载 BepInEx 5.4.23.5 (win x64) 与 NVDA Controller Client (x64)，
编译插件并组装 `mod\package\`。第三方二进制不入库，全靠这个脚本复现。
需要 .NET SDK（本项目用 10.0.301 验证过）。

> `build.ps1` 是 `.ps1`，必须保存为 **UTF-8 带 BOM** —— Windows PowerShell 5.1
> 读无 BOM 的脚本会按 GBK 解码，中文注释变乱码并直接语法错误。

### 目录结构

```
.
├─ 无障碍可行性验证.md          技术可行性分析（含实测数据）
├─ 测试问卷.md                  实机验收清单
│
├─ mod/
│  ├─ build.ps1                 下依赖 → 编译 → 组包
│  ├─ release.ps1               打发布 zip（走 GitHub Releases）
│  ├─ src/BelfryA11y/
│  │  ├─ Plugin.cs              配置、生命周期与全部 Harmony 补丁点
│  │  ├─ Reader.cs              剧情朗读状态机（配音判定、重读缓冲区入口）
│  │  ├─ Repeat.cs              重读缓冲区（唯一出口；只收剧情与选项）
│  │  ├─ Choices.cs             选项朗读与数字键选择
│  │  ├─ KeyEdge.cs             带「松开闩锁」的单次按键检测
│  │  ├─ Hotkey.cs              按键描述解析（`Alt+Shift+F9` 这类修饰键组合）
│  │  ├─ Speech.cs              Tolk / NVDA / 争渡 / SAPI 后端调度，含运行中切换
│  │  ├─ Nvda.cs                NVDA Controller Client 封装
│  │  ├─ Zdsr.cs                争渡读屏 ZDSRAPI 封装（注册表找安装目录 + 运行时加载 + 可用性判据）
│  │  ├─ Sapi.cs                SAPI 兜底（纯 P/Invoke，不走 COM 后期绑定）
│  │  ├─ TextProc.cs            说话人名与台词的朗读加工
│  │  └─ UiNarrator.cs          界面焦点朗读（A 路线；不接管按键、不扫屏）
│  ├─ licenses/                 第三方许可证与 THIRD-PARTY-NOTICES
│  └─ package/                  安装包（直接拷进游戏根目录）
│     ├─ 安装说明.md            ← 用户文档，先看这个
│     └─ 常见问题.md            故障排查
│
├─ docs/
│  └─ 交互形态判定.md           第 0 条纪律：A 路线判定、逐界面清点、遗留缺陷
│
├─ probe/                       实机探针：验证补丁点、转储场景树、驱动按键
│  └─ evidence/                 实机证据（**只收录不含剧本文本的材料**）
│
├─ tools/                       分析脚本（UnityPy 提取剧本、统计）与提交闸门
│
└─ （以下目录不入库，见 .gitignore）
   extracted/    从游戏提取的剧本文本（版权内容）
   decompiled/   反编译的游戏代码（版权内容）
   mod/dist/     发布 zip（只进 GitHub Releases）
```

### 模组做了什么

| 功能 | 挂载点 |
|---|---|
| 抓住当前行 + 配音判定 | `DialogueCommandExecutor.ExecuteDialogue`（Prefix） |
| 朗读无配音剧情文本 | `UISceneController.StartTyping`（Postfix） |
| 朗读手书演出 | `ShoushuDialoguePresenter.PresentLineAsync`（Prefix） |
| 朗读选项 | `ChoiceHandler.ExecuteSelectionLogic` / `ExecuteRealTimeLogic`（Postfix） |
| 数字键 1-9 选择选项 | 反射读 `ChoiceHandler.activeReplyButtons`，直接 `onClick.Invoke()` |
| 限时选择延长倒计时 | `ChoiceHandler.AutoDestroyAfterTime`（只改 `ref float delay`） |
| 朗读手机消息 / 表情 | `PhoneDialogueManager.AddMessage` / `HandleExpressionMessage` |
| 手机选项 | `PhoneDialogueManager.HandleChoiceMessages` |
| **界面焦点朗读** | `EventSystem.SetSelectedGameObject`（只读，不接管） |
| **存档槽刷新朗读** | `SaveSlotUI.Refresh`（只在该槽持有焦点时重念） |
| **标题旋转菜单朗读** | `ClockwiseMenuController.InitializeButtonPositions` / `RotateMenuBySteps` / `HandleKeyboardGamepadInput`（只朗读正中项） |
| **真实语音开播（补配音判定）** | `DialogueCommandExecutor.PlayVoiceDirectly` / `AudioPlaybackManager.PlayVoice`（只通知 Reader） |

**判定有无配音的方式（0.1.0.4）**：按可信度从高到低 ——
`DialogueScene.VoiceFilename` 非空且不是 `none/null/0/-1` 占位值；
`PlayVoiceDirectly` / `PlayVoice` 实际开播；pending 与屏幕文字不一致时用
`ScriptEngine.GetCurrentDisplayedScene()` 重取当前行；仍取不到时，若 1.25 秒内
听到过语音就按有配音处理。有配音的行不朗读（包括角色名），正文只进重读缓冲区。

### 几条踩过的坑（改之前请先读）

- **绝不对迭代器方法用「Prefix 返回 false 跳过」**：那会让它返回 `null`，
  而调用方是 `StartCoroutine(...)`。`ChoiceHandler.AutoDestroyAfterTime` 只能改 `ref` 参数
- **不要接管游戏自己的界面按键**：`EventSystem` 选中态、`GlobalFocusFixer`、
  `UIAutoFocusOnEnable`、`SaveSlotUI.ISubmitHandler` 都是游戏自己的路径。
  旧版 UiNav 自己维护焦点、再 `Button.onClick.Invoke()` 存档槽，正是
  「存/读执行两次、焦点被抢回、空槽全念一样」的来源。0.1.0.4 已删掉整条路径
- **重读缓冲区不是日志**：菜单焦点、状态提示、「已选择 N」、表情提示、
  语音后端切换都不许进去；只有剧情文本与选项可以
- **Harmony 前缀的参数名必须和运行时一致，不是和反编译结果一致**：
  `HandleExpressionMessage` 的参数在反编译里叫 `dialogue`，
  运行时也叫 `dialogue` —— 写错名字会让 `PatchAll` 抛异常
  （其他补丁仍会生效，所以症状很隐蔽：只有一个功能不工作）
- **`Enum.TryParse("0")` 会成功但得到 `KeyCode.None`**（数值 0），不是 `Alpha0`。
  按键配置项要先自己映射单个数字
- **判断争渡（ZDSR）能不能用，看 `GetSpeakState()` ∈ {3,4}，不要看 `Speak()` 的返回值**：
  未授权或读屏没运行时 `Speak()` 照样返回 `0`。拿它当判据会得到
  「配置选了争渡、日志一片绿、耳朵一片安静」，而且无从排查
- **写「可切换」的功能键要用 `Hotkey.cs` 的解析器**，别只 `Enum.TryParse<KeyCode>`：
  后者表达不了 `Alt+Shift+F9`，而游戏占用 `F9` 时玩家需要的正是这种写法
- **别用 PowerShell 的文本 cmdlet 改源码**：`Get-Content -Raw` 在
  Windows PowerShell 5.1 下按 ANSI 代码页读取无 BOM 的 UTF-8，中文会变乱码
- **BepInEx 的日志是缓冲异步刷盘的**（约 2 秒一次）。用脚本读日志来驱动自动化
  测试时，读到「上一拍」是常态，必须等够时间

---

## 如何复现分析

分析过程依赖若干 Python 脚本（需 `UnityPy`）：

```powershell
pip install UnityPy
python tools/dump_textassets.py     # 导出 resources.assets 里的 5 张剧本表
python tools/script_stats.py        # 剧本规模与配音覆盖统计
python tools/scan_assets.py         # 扫描各 Unity 资源文件的对象类型
```

反编译游戏逻辑（需 `ilspycmd`）：

```powershell
dotnet tool install --global ilspycmd
ilspycmd -p -o decompiled "<游戏目录>\The Belfry_Data\Managed\Assembly-CSharp.dll"
```

实机探针（把 BepInEx 挂进游戏，转储运行时场景树与补丁点清单）：

```powershell
cd probe
.\run_probe.ps1
```

生成的 `extracted/`、`decompiled/` 均为游戏版权内容，**已被 .gitignore 排除，
请勿提交或分发**。

---

## 合规说明

**《钟塔》的著作权属于 可味玩KawayiPlay。**
本仓库不是他们的项目，也没有得到他们的授权或背书。
下面的说明只是「我们做了什么、没做什么」，不构成对他们的任何主张。

- 在绝大部分国家和地区，为自己使用而修改你**合法拥有**的软件通常是允许的；
  但把**修改后的软件提供给第三方**，以及**绕过技术保护措施**，
  在绝大部分国家和地区都是**不被允许**的。
  各国规定不尽相同，请以你所在地的法律为准。
- 本补丁因此**不包含任何游戏资源**，只发布补丁代码；发布包（BepInEx 运行时 +
  补丁 + 说明）通过本仓库的 Releases 提供，其中**不含游戏本体、不含任何游戏资源**。
- 补丁不绕过任何技术保护措施，不修改、不替换、不再分发游戏文件。
- 证据目录 `probe/evidence/` 只收录**不含剧本文本**的材料：

  | 文件 | 是否含游戏内容 |
  | --- | --- |
  | `scene_tree.txt` | 否 —— 只有 Unity 对象名与组件类型 |
  | `probe_full_dump.log` | 否 —— 探针不打台词，只记类型名、方法名、标志位 |
  | `README.md` | 否 —— 结论摘要，引用处已隐去原文 |

  会话日志（`[朗读]` 行就是剧本原文）与游戏截图**故意不入库**，
  见 `.gitignore` 第 3 节。
- **再次请求：请通过 Steam 购买正版。** 这是一款由 可味玩KawayiPlay
  独立完成的作品，他们的劳动成果值得被正当地支持 ——
  本补丁存在的意义是让更多人**玩得上**，不是替代购买。

---

## 许可

补丁代码与文档采用 [MIT 许可](LICENSE) 发布，附加的署名要求与免责条款见 [NOTICE.md](NOTICE.md)。

简要说明：

- **可自由使用、修改、再分发**（含商用），但须标注出处 —— 本仓库地址与作者
  Nornageste-mh；若你做了修改，须注明「已修改」，不得让人误以为修改版出自原作者。
- **本项目为非官方第三方工具**：本模组是非官方玩家自制补丁，与游戏开发商、发行商可味玩KawayiPlay 无任何关系，未获其授权或背书。游戏著作权归他们所有，本仓库只发布补丁代码与文档，不含任何游戏资源。
- **按「现状」提供，不承担任何责任**：因使用本软件导致的游戏存档损坏、游戏崩溃、
  账号受限、或与游戏厂商及任何第三方产生的争议与索赔，作者与贡献者均不负责。
  是否使用请自行判断并自担风险。

第三方组件的许可与出处详见 [NOTICE.md](NOTICE.md)。

### 发布包里的第三方组件

发布包里除了我们自己的 `BelfryA11y.dll`，还有十来个第三方二进制 ——
**BepInEx 官方 zip 里一个许可证文件都不带**，所以这些得我们自己列。

| 组件 | 上游 | 版本 | 许可证 |
|---|---|---|---|
| `BepInEx.dll` / `BepInEx.Preloader.dll` | [BepInEx/BepInEx](https://github.com/BepInEx/BepInEx) `v5-lts` | 5.4.23.5 | MIT |
| `BepInEx.Harmony.dll` / `HarmonyXInterop.dll` / `0Harmony20.dll` | [BepInEx/BepInEx.Harmony](https://github.com/BepInEx/BepInEx.Harmony) | 5.4.23.5 内置 | MIT |
| `0Harmony.dll` | [BepInEx/HarmonyX](https://github.com/BepInEx/HarmonyX) | 2.9.0 | MIT |
| `Mono.Cecil` / `.Mdb` / `.Pdb` / `.Rocks` | [jbevain/cecil](https://github.com/jbevain/cecil) | 0.10.4 | MIT |
| `MonoMod.RuntimeDetour.dll` / `MonoMod.Utils.dll` | [MonoMod/MonoMod](https://github.com/MonoMod/MonoMod) | 22.01.29.01 | MIT |
| `winhttp.dll` | [NeighTools/UnityDoorstop](https://github.com/NeighTools/UnityDoorstop) | 4.5.0 | **LGPL-2.1** |
| `nvdaControllerClient.dll` | NV Access Controller Client | API 2.0 | **LGPL-2.1** |

完整版权行与各许可证全文见 [`mod/licenses/`](mod/licenses/)，
逐项说明见 [`mod/licenses/THIRD-PARTY-NOTICES.txt`](mod/licenses/THIRD-PARTY-NOTICES.txt)。

### 一条容易记反的事

**BepInEx 5 是 MIT，BepInEx 6 才是 LGPL-2.1。**

同一个仓库，`master` 分支是 v6、`v5-lts` 分支是 v5，凭印象很容易记反。
本项目用的一直是 5.4.23.5（Mono 后端），走的是 MIT。

（上一个仓库 TransparentHer 恰好在这里踩过：动手前以为 BepInEx 5 是 LGPL-2.1，
逐个版本标签去取 LICENSE 才发现反了。本仓库在写文档时也凭印象写错过一次，
是同族仓库的 README 把这条纠正回来的。）

### LGPL 组件怎么合规

`winhttp.dll`（UnityDoorstop）与 `nvdaControllerClient.dll`（NVDA Controller
Client）以 LGPL-2.1 授权。二者都以**未经修改的独立动态库**形式随包分发，
本补丁既没改它们，也没把它们静态链接进自己的程序集 ——
即 LGPL-2.1 第 6(b) 条所说的「使用共享库机制」，因此**不触发源码分发义务**，
但仍须随包附上许可证全文 + 显著声明 + 源码获取途径。
这三件事都写在 `THIRD-PARTY-NOTICES.txt` 的第二、三节，许可证全文随包分发。

### 我们不分发的东西

- 游戏本体、任何游戏资源（立绘、语音、剧本原文）
- `extracted/`（提取的剧本）与 `decompiled/`（反编译产物）—— 已 gitignore
- 含台词的会话日志与游戏截图 —— 已 gitignore，见 `.gitignore` 第 3 节
- `BepInEx/` 运行时生成物（`interop/`、`cache/`、`config/`）
