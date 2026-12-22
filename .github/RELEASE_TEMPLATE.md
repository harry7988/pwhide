# pwhide {TAG}

> **EN** — A local password-proxy CLI for AI coding tools: the AI only ever sees `{{placeholders}}` and results; real passwords never enter the conversation.
> **中文** —— 面向 AI 编程工具的本地密码代填 CLI：AI 只看到占位符和执行结果，密码永远不进入对话上下文。
>
> Each section is English first, then Chinese. / 每节先英文后中文。Changes are maintained in [`CHANGELOG.md`](https://github.com/harry7988/pwhide/blob/main/CHANGELOG.md). / 变更记录维护于 `CHANGELOG.md`。

<!--
  维护说明（不会出现在发布说明里）：`scripts/release-notes.sh <TAG>` 按该标签发布时的状态渲染本模板。
  只在某个版本之后才成立的表述，用版本标记块包起来（标记必须独占一行；块可以嵌套）：
    开始标记 `<!-- since X.Y.Z -->`：之后的内容仅在 TAG >= X.Y.Z 时保留
    分支标记 `<!-- else [A.B.C] -->`：之后的内容仅在 TAG < X.Y.Z 时保留（带 A.B.C 时还要求 TAG >= A.B.C）
    结束标记 `<!-- /since -->`
  回填历史 release 时才用得到替代分支，当前版本始终取主分支。
-->

## 📦 Artifacts / 产物

| Platform / 平台 | Architecture / 架构 | File / 文件 | GUI / 图形界面 |
|---|---|---|---|
| macOS | Apple Silicon | `pwhide-osx-arm64.tar.gz` | CLI only / 仅 CLI |
| macOS | Intel | `pwhide-osx-x64.tar.gz` | CLI only / 仅 CLI |
| Linux | x64 | `pwhide-linux-x64.tar.gz` | CLI only / 仅 CLI |
| Linux | arm64 | `pwhide-linux-arm64.tar.gz` | CLI only / 仅 CLI |
<!-- since 0.9.0 -->
| **Windows** | **x64** | **`pwhide-win-x64.zip`** | ✅ **includes `PwHide.Gui.exe` / 内含图形界面** |
<!-- else -->
| Windows | x64 | `pwhide-win-x64.zip` | CLI only / 仅 CLI |
<!-- /since -->
| Windows | arm64 | `pwhide-win-arm64.zip` | CLI only / 仅 CLI |

**EN**
- Native AOT single-file binaries, no runtime to install. Unpack the archive for your platform and put `pwhide` (`pwhide.exe` on Windows) on your `PATH`.
<!-- since 0.9.0 -->
- The Windows x64 package contains the GUI `PwHide.Gui.exe` — no separate download. Every other package is CLI-only.
<!-- /since -->
- The binaries are not code-signed. Windows SmartScreen may warn on first launch (*More info → Run anyway*); on macOS see *Gatekeeper* under Known limitations.
<!-- since 0.9.0 -->
- The GUI and the CLI share the same encrypted vault (`~/.pwhide`): a change made in one is instantly visible in the other.
<!-- /since -->

**中文**
- Native AOT 单文件二进制，无需安装运行时。解压对应平台的压缩包，把 `pwhide`（Windows 为 `pwhide.exe`）放入 `PATH`。
<!-- since 0.9.0 -->
- Windows x64 包内含图形界面 `PwHide.Gui.exe`，无需单独下载；其余包均为纯 CLI。
<!-- /since -->
- 二进制未做代码签名。Windows SmartScreen 首次运行可能提示（*更多信息 → 仍要运行*）；macOS 见"已知限制"中的 Gatekeeper。
<!-- since 0.9.0 -->
- GUI 与 CLI 共用同一加密库（`~/.pwhide`）：一边的改动另一边即时可见。
<!-- /since -->

## ✅ Verify / 校验（防篡改）

```sh
shasum -a 256 --check SHA256SUMS --ignore-missing
```

**EN** — `SHA256SUMS` lists the SHA-256 of every archive of this release; verify before trusting a binary.
**中文** —— `SHA256SUMS` 包含本次发布所有产物的哈希值，使用前请先校验。

## 🆕 Changes in {TAG} / {TAG} 变更

<!-- CHANGES -->

## 🚀 Quick start / 快速上手

```sh
pwhide init                                          # set the master passphrase / 设置主口令
<!-- since 0.4.0 -->
pwhide keychain set                                  # (recommended) store it in the OS keychain → zero interaction / （推荐）存入系统钥匙串，之后免交互
<!-- /since -->
pwhide set db -t database -u root -T prod -f host=127.0.0.1   # a human records the credential (hidden input) / 人来录入（隐藏输入）
pwhide list --json                                   # metadata only, no secrets / 仅元数据，无密码
pwhide exec -- mysql -u {{db.user}} -p{{db}} -e "SELECT 1"    # the AI writes placeholders only / AI 只写占位符
```

Optional: `pwhide harden` enables admin-level write protection (the vault can only be replaced wholesale).
可选：`pwhide harden` 启用管理员级写保护（密码文件只能整体覆盖）。

**EN** — Passwords flow only between the encrypted vault and the child process: never into the AI conversation, the terminal echo, logs, or shell history.
**中文** —— 密码只在加密库与子进程之间流动，**永不进入 AI 对话上下文、终端回显、日志或 shell history**。

<!-- since 0.9.0 -->
## 🖥️ Windows GUI / Windows 图形界面

`PwHide.Gui.exe` (inside `pwhide-win-x64.zip`) is a Windows Forms app for people who prefer not to memorize commands.

**EN**
<!-- since 0.11.0 -->
- Unlock with the master passphrase, then **list, create, edit, and delete** entries. Creating an entry whose name already exists is refused (use *Edit…*).
<!-- else -->
- Unlock with the master passphrase, then **list, create, and delete** entries.
<!-- /since -->
- Each custom field can be encrypted or plain.
<!-- since 0.11.0 -->
- *Edit* (double-click an entry): change type / username / tenant / plain fields, add or remove fields, rename the entry.
- Passwords and encrypted fields are **never shown** — they can only be overwritten (leave blank to keep the current value).
<!-- else -->
- Passwords and encrypted field values are **never shown**.
<!-- /since -->
- Weak-password warnings and a placeholder viewer; shares the vault with the CLI.
- Boundary: `exec`, keychain, passphrase rotation, and hardening stay in the CLI. If the vault is hardened, do writes from a terminal.

**中文**
<!-- since 0.11.0 -->
- 用主口令解锁后，**可视化列出、新建、编辑、删除**条目。新建时重名会被拒绝（修改请用*编辑…*）。
<!-- else -->
- 用主口令解锁后，**可视化列出、新建、删除**条目。
<!-- /since -->
- 每个自定义字段可选加密或明文。
<!-- since 0.11.0 -->
- *编辑*（双击条目）：修改类型 / 账号 / 租户 / 明文字段，增删字段，给条目改名。
- 密码与加密字段**永不显示**——只能覆盖（留空 = 保持现值）。
<!-- else -->
- 密码与加密字段值**永不显示**。
<!-- /since -->
- 弱密码警告与占位符查看器；与 CLI 共用加密库。
- 边界：`exec`、钥匙串、口令轮换、加固仍由 CLI 提供。库已加固时，写操作请在终端完成。
<!-- /since -->

## ⚠️ Known limitations / 已知限制

**EN**
- **Inline-argument mode** (`pwhide exec -- mysql -u root -p{{db}}`): the password is briefly visible to `ps` while the child runs. Prefer **env injection** (`--env`) or **script-stdin** (`-f`).
- **Windows `cmd.exe`** quoting is a known minefield — prefer PowerShell (`pwsh`).
- **macOS Gatekeeper** may block the first run: `xattr -d com.apple.quarantine pwhide`.
<!-- since 0.11.0 -->
- **Output encoding on Windows**: consoles always render correctly (`WriteConsoleW`). For pipes, pwhide writes UTF-8 in Git Bash / MSYS2 / WSL and the console code page in cmd / PowerShell; force a choice with `PWHIDE_OUTPUT_ENCODING` or `pwhide doctor --output-encoding`. `pwhide doctor` shows the active channel.
<!-- else 0.3.1 -->
- **Output encoding on Windows**: consoles render correctly (`WriteConsoleW`). Pipes follow the console code page; in UTF-8 terminals such as Git Bash / MSYS2 / WSL set `PWHIDE_OUTPUT_ENCODING=utf8`.
<!-- /since -->

**中文**
- **内联参数模式**（`pwhide exec -- mysql -u root -p{{db}}`）下，密码在子进程运行期间 `ps` 短暂可见。推荐优先使用**环境变量注入**（`--env`）或**脚本 stdin**（`-f`）模式。
- **Windows `cmd.exe`** 的引号规则是已知深坑，推荐优先使用 PowerShell（`pwsh`）。
- **macOS Gatekeeper** 首次运行可能被拦截：`xattr -d com.apple.quarantine pwhide`。
<!-- since 0.11.0 -->
- **Windows 输出编码**：真实控制台下始终正确显示（`WriteConsoleW`）。管道场景：Git Bash / MSYS2 / WSL 输出 UTF-8，cmd / PowerShell 按控制台代码页转码；可用 `PWHIDE_OUTPUT_ENCODING` 或 `pwhide doctor --output-encoding` 手工指定。`pwhide doctor` 会显示当前通道。
<!-- else 0.3.1 -->
- **Windows 输出编码**：真实控制台下正确显示（`WriteConsoleW`）。管道按控制台代码页转码；Git Bash / MSYS2 / WSL 等 UTF-8 终端需设置 `PWHIDE_OUTPUT_ENCODING=utf8`。
<!-- /since -->

## 📚 More / 更多文档

- Website / 网站: **https://www.pwhide.com**
- Quick start / 快速上手 · [guide.en.md](https://github.com/harry7988/pwhide/blob/main/docs/guide.en.md) · [guide.zh-CN.md](https://github.com/harry7988/pwhide/blob/main/docs/guide.zh-CN.md)
- AI deployment runbook / AI 部署手册 · [ai-deploy-guide.en.md](https://github.com/harry7988/pwhide/blob/main/docs/ai-deploy-guide.en.md) · [ai-deploy-guide.md](https://github.com/harry7988/pwhide/blob/main/docs/ai-deploy-guide.md)
- Threat model / 威胁模型 · [threat-model.en.md](https://github.com/harry7988/pwhide/blob/main/docs/threat-model.en.md) · [threat-model.md](https://github.com/harry7988/pwhide/blob/main/docs/threat-model.md)
- AI Skill / AI 技能: `skills/pwhide/install.sh`
- License / 许可证: MIT
