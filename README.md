# 一键加速（PC Boost）

Windows 10/11 桌面小工具，单文件、免安装、不需要管理员权限。横向手机屏比例小窗（逻辑 560×260，2.15:1，比 20:9 横屏略窄）：左边一个 **一键加速** 按钮，右边显示状态和结果；顶栏有 **深度清洁** 和 **持续优化** 两个按钮/开关。

同时支持**命令行安全模式 / JSON 输出**和**可选自动守护（托盘、全局热键、内存阈值触发）**，方便脚本、计划任务和挂机使用（见下）。普通双击启动仍然不驻留托盘、不注册热键。

## 下载与安装

- GitHub 发布页：<https://github.com/liu2-nimi/pcboost/releases/latest>
- **Windows 安装包（推荐）**：[PCBoost-Installer-1.0.0.zip](https://github.com/liu2-nimi/pcboost/releases/download/v1.0.0/PCBoost-Installer-1.0.0.zip)。下载并解压，双击 `install.cmd`：安装到当前用户的 `%LOCALAPPDATA%\Programs\PCBoost`（**不需要管理员权限**），自动创建桌面和开始菜单快捷方式并启动，并登记到系统“设置 → 应用”的卸载列表。开始菜单里有“一键加速”和“卸载 一键加速”。安装脚本源码在 [installer/](installer/)，可直接审阅；若 Windows 对未签名脚本弹安全提示，若介意请改用下面的绿色版。
- **免安装绿色版**：[PCBoost-Portable-1.0.0.zip](https://github.com/liu2-nimi/pcboost/releases/download/v1.0.0/PCBoost-Portable-1.0.0.zip)。下载并解压后直接运行 `一键加速.exe`，不写注册表、不创建快捷方式。
- 文件校验：[SHA256SUMS.txt](https://github.com/liu2-nimi/pcboost/releases/download/v1.0.0/SHA256SUMS.txt)。

## 使用

双击 `dist\一键加速.exe`，点 **一键加速**（或按回车）。想放桌面：右键该 exe → 显示更多选项 → 发送到 → 桌面快捷方式。

- 窗口可拖动；`Esc` 或右上角 `×` 关闭；`—` 最小化。
- 加速完成后，右侧显示：内存占用变化、整理的内存量、空闲进程处理结果、临时文件清理量、DNS 刷新状态。

## 持续优化与深度清洁

- **持续优化（1 秒循环）**：打开右上角开关后立即做一次安全整理，完成后约 1 秒自动开始下一轮；状态区显示“持续优化中 · 下次 N 秒后”和“第 N 轮 · 仅安全整理，不关闭进程”。关闭开关后，当前这一轮完成即停止。它只做三项安全整理（内存工作集、24 小时前 `%TEMP%`、DNS），**永远不关闭进程、不弹确认框**。适合临时挂机清理；不建议长期开着（每轮都会占用一点 CPU/IO）。
- **深度清洁（逐个确认后关闭后台应用）**：点顶栏琥珀色 **深度清洁** 按钮，扫描**同账户、同会话**中所有**没有可见顶层窗口、非系统目录程序且不在保护名单**的应用进程；不要求运行满 30 分钟，也不看 CPU 是否空闲。扫描后先弹“确认深度清洁”清单（按名称分组，显示数量与占用内存），**默认按钮是“否”**。
  - 选 **是**：对清单逐个再次核对 PID、进程名、启动时间、会话、账户、是否有可见窗口、是否为系统路径/保护名后结束进程；结果显示关闭了几个、释放了多少。
  - 选 **否** 或关掉确认框：**不结束任何进程**，状态显示“已取消 · 没有关闭任何应用”。
  - 开始深度清洁会自动关闭正在运行的“持续优化”，避免一边定时清理、一边杀进程。
  - **警告**：符合条件的同账户无窗口应用都会被列出，可能包括浏览器后台助手、托盘工具、聊天软件后台插件等；关闭会丢失未保存状态且无法撤销。系统进程、有可见窗口的应用、其他账户的进程和需要管理员权限的进程不会被强行结束。**不认识清单里的名字就选“否”。**

## 命令行 / 自动化

```powershell
.\dist\一键加速.exe --help             # 帮助
.\dist\一键加速.exe --boost            # 安全清理：不显示窗口、不关闭任何进程
.\dist\一键加速.exe --boost --json     # 单行 JSON，适合脚本
.\dist\一键加速.exe --auto             # 自动守护：托盘常驻；内存连续 3 次 ≥85% 就自动安全清理
.\dist\一键加速.exe --auto --threshold 85 --interval 5 --cooldown 10
.\dist\一键加速.exe --auto --json      # 守护事件 NDJSON：guard_started / boost_started / boost_finished
```

- `--boost` 只做三项安全整理：内存工作集整理、`%TEMP%` 中超过 24 小时未修改的临时文件清理、DNS 缓存刷新。**不会关闭进程，也不会扫描空闲进程**。
- `--json` 和 `--boost` 一起用时输出单行 JSON；和 `--auto` 一起用时输出每行一个 JSON 事件（NDJSON）。`--boost` 的 JSON 包含 `ok`、`elapsed_ms`、`memory`（前后占用/可用）、`trim`（整理字节、进程数、跳过数）、`temp`（清理字节、文件数、目录数、跳过数）、`dns_flushed`、`processes_closed`（恒为 0）。
- `--auto` 是本次新增的**自动守护**：托盘图标实时显示内存占用并带气泡结果；默认每 5 秒采样一次，连续 3 次达到 85% 才整理一次，之后冷却 10 分钟；`--threshold` 1–100、`--interval` 1–60 秒、`--cooldown` 1–1440 分钟可调；右键托盘可“打开主窗口 / 立即一键加速 / 退出自动守护”；全局热键 **Ctrl+Alt+B** 可立即触发安全整理。**自动守护只做 `--boost` 的三项安全整理，绝不关闭进程。**
- `--boost` 与 `--auto` 互斥；`--threshold` / `--interval` / `--cooldown` 只能和 `--auto` 一起用。
- 退出码：`0` 成功，`1` 执行失败，`2` 参数错误。
- 实测示例（2026-12-24）：`--boost --json` 退出码 0，`elapsed_ms=35`，内存占用 `75% → 75%`，整理 `89,788,416` 字节 / 3 个进程，临时文件 0 个，`dns_flushed=true`，`processes_closed=0`。

## 点一下后发生什么

1. **检查长时间静默的后台进程**（只检查，不立即关闭）。找到符合条件的候选后，会弹出标题为“确认关闭空闲后台进程”的确认框，逐个列出进程名（PID）和占用内存；默认按钮是 **否**。
   - 选 **是**：只尝试关闭列表中当次确认的进程，然后继续整理内存、清临时文件、刷新 DNS。
   - 选 **否**：不关闭任何进程，直接继续后面的三项整理。
   - 没有候选进程：跳过关闭步骤，直接整理。
2. **整理内存工作集**：对当前用户有权限操作的用户进程调用 `EmptyWorkingSet`，让不活跃的内存页转入系统待机内存或页面文件。不会结束这些进程。
3. **清理临时文件**：只删除 `%TEMP%` 目录中 **超过 24 小时未修改** 的文件及完全清空的旧目录。跳过正在使用、无权限、链接/重解析点以及系统保护目录。
4. **刷新 DNS 缓存**：调用系统 DNS 缓存刷新接口；失败时回退到 `ipconfig /flushdns`。

## “长时间不用的进程”怎么判定

没有可靠的“最后使用时间”公开接口，所以这里用的是保守近似，满足以下**全部**条件才列为候选并在弹窗中交给你确认：

- 与当前程序同一账户、同一 Windows 会话；
- PID 大于 4、不是本程序自身，且不在系统/Explorer/终端/输入/开始菜单/安全中心等的保护名单中；
- 枚举不到任何可见顶层窗口；
- 进程已启动 **至少 30 分钟**，工作集 **至少 32 MB**；
- 连续观察 **1.2 秒** 内消耗的 CPU 时间不超过 **0.04 秒**（即当时没有明显 CPU 活动）。

注意：这是“长时间运行 + 当前静默”的近似，不是“最近多久没有被使用”。一个你刚用过、这会儿正睡着的后台进程也可能被列出来。弹窗会显示具体名称，请核对；不确定就选 **否**。关闭进程会丢失其中未保存的状态且无法撤销，**只有你点“是”才会关闭**。

关闭前还会逐个再次核对：PID 存在、进程名匹配、启动时间未变、仍在同一会话、属于当前用户、没有可见窗口、不在保护名单内；任何一项不符就跳过并在结果里写“关闭 N/M 个空闲进程”。结果中“未关闭进程”可能表示没有候选、你选了“否”或扫描失败；仅在扫描失败时第二行会显示“进程检查失败”。

## 效果和边界（重要）

- “内存占用”是**被进程占用的物理内存比例**，不是分数。`EmptyWorkingSet` 后数字可能下降几个百分点，但工作集被挪到待机内存/页面文件，**并不等于整机速度提升了同样的幅度**；内存页之后仍可能被重新调入。实测中甚至出现过整理 518 MB 后占用率从 66% 到 67% 的情况（其他进程的瞬时变化），所以请把“整理量”和“加速幅度”分开看。
- 连续点击通常一次比一次释放得少；此工具不修改启动项、不碰注册表、不清理个人文件、不联网、不安装驱动。
- 真正的常见卡顿原因（后台程序抢 CPU/磁盘、启动项过多、磁盘空间不足、驱动或软件故障）不会被直接解决。关闭进程步骤能释放部分内存，但请先保存工作、核对列表。
- 实时内存占用高本身不一定有害：Windows 会利用空闲内存做缓存。不要为了追求低百分比反复运行。

## 安全设计

- 需要管理员权限的进程会因权限不足被跳过（`EmptyWorkingSet` 打开失败），程序本身以 `asInvoker` 运行，不请求提权。
- 不自动关闭任何进程：一键加速的扫描与关闭分离；“深度清洁”同样先列出完整清单，必须用户在确认框里明确点“是”才关闭，默认选项是“否”；打开持续优化只做不关进程的三项安全整理。开始深度清洁会自动退出持续优化。
- 临时文件清理拒绝磁盘根目录和系统/用户配置目录；跳过链接/重解析点，不跟随到目录外；只处理 `%TEMP%` 下超过 24 小时未修改的文件。
- 加速在后台线程执行，界面显示“正在加速…”并禁用按钮防重复点击；关闭窗口时后台线程不会阻塞退出。
- 所有按钮、开关和状态文本都在可访问性树中；`一键加速`、`深度清洁` 可用键盘/UIA `Invoke` 触发，`持续优化` 是可用 UIA `Toggle` 切换的复选框。

## 已验证

- **自动化测试：83 项全过**（`RESULT passed=83 failed=0`）。覆盖：临时文件/链接安全边界、内存读取、工作集整理、DNS 刷新、完整流程；进程关闭策略的 14 项边界（可见窗口、其他用户/会话、年龄、CPU、内存大小、系统 PID、保护名单等）；扫描候选均满足年龄/大小阈值；用无窗口 `ping` 子进程验证“新进程被公开关闭逻辑拒绝、启动时间不匹配被拒绝、核对通过后由清理器关闭”；**自动守护策略 21 项**（85%/3 次/10 分钟边界、阈值包含 100、连续计数、未达标中断重置、冷却抑制、冷却后重新计满才触发、时钟回拨按冷却处理、非法参数拒绝）；**深度清洁 21 项**（14 项策略边界：可见窗口/异用户/异会话/自身/PID 4/受保护名/Windows 目录/空路径等一律拒绝；真实无窗口非系统 dummy 的扫描发现、错误启动时间拒绝、Windows 目录进程拒绝、核对后成功关闭）。测试见 `tests\EngineTests.cs`，运行 `test.ps1`。
- **命令行与自动守护集成检查：21 项全过**（`test-auto.ps1`，`RESULT auto_checks_failed=0`）。`--help` 退出码 0 且中文输出正常；`--json` 单独 → 2；未知参数 / `--boost --auto` / 无 `--auto` 的 `--threshold` / 阈值越界 / 间隔越界 → 2；`--boost --json` → 0，JSON 可解析，`ok=true`、`mode=safe-cli`、`processes_closed=0`、`dns_flushed=true`（本次 `elapsed_ms=64`、整理 167,993,344 字节 / 5 个进程）；`--auto --json --threshold 1 --interval 1 --cooldown 1` 真实启动后收到 `guard_started`（`hotkey_registered=true`、`threshold=1`、`consecutive=3`、`interval_ms=1000`、`cooldown_s=60`）→ 三次采样触发 `boost_started(source=auto)` → `boost_finished(ok=true, dns_flushed=true)`（本次 `before_pct=73`、`after_pct=73`、整理 38,903,808 字节、`elapsed_ms=34`）。
- **全局热键路径实测**（`test-hotkey.ps1`）：`--auto --json --threshold 100 --interval 1 --cooldown 1` 启动后，向守护进程隐藏窗口投递 `WM_HOTKEY`（模拟系统热键消息）→ 日志出现 `boost_started(source=hotkey)` → `boost_finished(ok=true)`。真实按键之外的消息路径已验证；热键注册返回 `true`。
- GUI 同样从最终构建启动，窗口 1120×520，无控制台窗口残留；普通模式不创建托盘、不注册热键。
- **界面实测**（真实 2880×1800、200% 缩放，窗口 1120×520，逻辑 560×260，宽高比 2.154:1）：标题/副标题、左侧“一键加速”按钮与说明、右侧状态/结果面板、顶栏“深度清洁”和“持续优化”、底部两行说明、右上最小化/关闭和圆角均完整显示；可访问性树中的按钮、CheckBox 均可操作。截图：`artifacts\ui-ready.png`（准备就绪）、`artifacts\ui-continuous.png`（持续优化第 2 轮进行中）、`artifacts\ui-result.png`（持续优化一轮完成、显示下次 1 秒）。
- **持续优化实测**：最终构建中打开“持续优化”开关后，状态显示“持续优化中 · 下次 1 秒后”；继续观察出现“正在加速…”“第 2 轮 · 仅安全整理，不关闭进程”，说明 1 秒自动循环生效；关闭开关并等当前轮完成后不再自动触发（此前 60 秒版本的同一路径已完整验证关闭后停止，1 秒版靠同一状态机）。
- **最终构建重跑**：`test-auto.ps1` 通过（`auto_checks_failed=0`，本轮自动触发 `before_pct=72 after_pct=72 trimmed_bytes=4517888 elapsed_ms=31`、热键注册为 true、NDJSON 三类事件齐全）；`test-hotkey.ps1` 通过（`PASS? True sent=7 events=3 hotkey_registered=True`）。深度清洁未在真机确认框点“是”（那会结束当前用户的多个无窗口应用），确认框/取消路径和引擎由上面的策略与 dummy 测试覆盖。
- 当前比例版本点击实测：**加速完成 · 用时 1.4 秒，内存 70% → 70%，工作集整理 351.18 MB，未关闭进程，临时文件 0 B，DNS 已刷新**。此前同一流程真机验证中，有候选时会弹出“确认关闭空闲后台进程”框；确认的一次结果为：2.1 秒、71% → 66%、整理 1.18 GB、关闭 1 个空闲进程（WeChatAppEx）、临时文件 0 B、DNS 已刷新。数字具有瞬时性。
- 本机多轮实测释放量差异较大（约 0.5–2.6 GB），数字具有瞬时性；请以上述边界为准。

## 同类项目对比

和 GitHub 上主流的 Windows 内存清理/加速工具（memreduct、WinMemoryCleaner、memory_cleaner、Quiesce）的逐项对比、数据来源和我们的强项/差距见 [GITHUB_COMPARISON.md](GITHUB_COMPARISON.md)。

## 从源码构建

需要 Windows 自带的 .NET Framework 4.x C# 编译器（`csc.exe`，不需要安装 .NET SDK）：

```powershell
powershell.exe -NoProfile -ExecutionPolicy Bypass -File .\build.ps1
powershell.exe -NoProfile -ExecutionPolicy Bypass -File .\test.ps1
powershell.exe -NoProfile -ExecutionPolicy Bypass -File .\test-auto.ps1
powershell.exe -NoProfile -ExecutionPolicy Bypass -File .\test-hotkey.ps1
powershell.exe -NoProfile -ExecutionPolicy Bypass -File .\installer\make-installer.ps1
```

源码在 `src\`：`BoostEngine.cs`（内存/临时文件/DNS）、`AutoBoostPolicy.cs`（自动触发策略，纯逻辑可测）、`AutoGuard.cs`（托盘、热键、定时采样与 NDJSON 事件）、`ProcessJanitor.cs`（空闲进程与深度清洁的候选策略、复核和安全关闭）、`MainForm.cs` / `Controls.cs` / `Theme.cs`（自绘界面）、`Native.cs`（Win32 接口）、`Program.cs`（GUI 入口、安全命令行模式、自动守护入口、控制台隐藏）。安装包由 `installer\make-installer.ps1` 生成（用 Windows 自带的 .NET ZipFile 打包，不依赖第三方工具）；安装逻辑源码在 `installer\`（`install.cmd` / `install.ps1` / `uninstall.ps1`）。这些 `.ps1` 含中文，必须保留 UTF-8 BOM 才能在 Windows PowerShell 5.1 下直接运行。重新生成图标用 `make-icon.ps1`。输出为 `dist\一键加速.exe`，发布产物在 `release\`。

当前构建（2026-12-25）：`dist\一键加速.exe`，88,576 字节；SHA-256 `EA3C0041EC68613C9B1403D0976E9D0F7F198DC59C0A2A9CFE3AB0057AF3EA4D`。
