# pwhide {TAG}

> **EN** — A local password-proxy CLI for AI coding tools: the AI only ever sees `{{placeholders}}` and results; real passwords never enter the conversation.
> **中文** —— 面向 AI 编程工具的本地密码代填 CLI：AI 只看到占位符和执行结果，密码永远不进入对话上下文。
>
> Each section is English first, then Chinese. / 每节先英文后中文。Changes are maintained in [`CHANGELOG.md`](https://github.com/harry7988/pwhide/blob/main/CHANGELOG.md). / 变更记录维护于 `CHANGELOG.md`。

## 📦 Artifacts / 产物

| Platform / 平台 | Architecture / 架构 | File / 文件 | GUI / 图形界面 |
|---|---|---|---|
| macOS | Apple Silicon | `pwhide-osx-arm64.tar.gz` | CLI only / 仅 CLI |
| macOS | Intel | `pwhide-osx-x64.tar.gz` | CLI only / 仅 CLI |
| Linux | x64 | `pwhide-linux-x64.tar.gz` | CLI only / 仅 CLI |
| Linux | arm64 | `pwhide-linux-arm64.tar.gz` | CLI only / 仅 CLI |
| **Windows** | **x64** | **`pwhide-win-x64.zip`** | ✅ **includes `PwHide.Gui.exe` / 内含图形界面** |
| Windows | arm64 | `pwhide-win-arm64.zip` | CLI only / 仅 CLI |

**EN**
- Native AOT single-file binaries, no runtime to install. Unpack the archive for your platform and put `pwhide` (`pwhide.exe` on Windows) on your `PATH`.
- The Windows x64 package contains the GUI `PwHide.Gui.exe` — no separate download. Every other package is CLI-only.
- The binaries are not code-signed. Windows SmartScreen may warn on first launch (*More info → Run anyway*); on macOS see *Gatekeeper* under Known limitations.
- The GUI and the CLI share the same encrypted vault (`~/.pwhide`): a change made in one is instantly visible in the other.

**中文**
- Native AOT 单文件二进制，无需安装运行时。解压对应平台的压缩包，把 `pwhide`（Windows 为 `pwhide.exe`）放入 `PATH`。
- Windows x64 包内含图形界面 `PwHide.Gui.exe`，无需单独下载；其余包均为纯 CLI。
- 二进制未做代码签名。Windows SmartScreen 首次运行可能提示（*更多信息 → 仍要运行*）；macOS 见"已知限制"中的 Gatekeeper。
- GUI 与 CLI 共用同一加密库（`~/.pwhide`）：一边的改动另一边即时可见。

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
pwhide init                                          # 1. set the master passphrase / 设置主口令
pwhide keychain set                                  # 2. (recommended) store it in the OS keychain → zero interaction / （推荐）存入系统钥匙串，之后免交互
pwhide set db -t database -u root -T prod -f host=127.0.0.1   # 3. a human records the credential (hidden input) / 人来录入（隐藏输入）
pwhide list --json                                   # 4. metadata only, no secrets / 仅元数据，无密码
pwhide exec -- mysql -u {{db.user}} -p{{db}} -e "SELECT 1"    # 5. the AI writes placeholders only / AI 只写占位符
```

Optional: `pwhide harden` enables admin-level write protection (the vault can only be replaced wholesale).
可选：`pwhide harden` 启用管理员级写保护（密码文件只能整体覆盖）。

**EN** — Passwords flow only between the encrypted vault and the child process: never into the AI conversation, the terminal echo, logs, or shell history.
**中文** —— 密码只在加密库与子进程之间流动，**永不进入 AI 对话上下文、终端回显、日志或 shell history**。

## 🖥️ Windows GUI / Windows 图形界面

`PwHide.Gui.exe` (inside `pwhide-win-x64.zip`) is a Windows Forms app for people who prefer not to memorize commands.

**EN**
- Unlock with the master passphrase, then **list, create, edit, and delete** entries.
- *Edit* (double-click an entry): change type / username / tenant / plain fields, add or remove fields, rename the entry.
- Passwords and encrypted fields are **never shown** — they can only be overwritten (leave blank to keep the current value).
- Weak-password warnings and a placeholder viewer; shares the vault with the CLI.
- Boundary: `exec`, keychain, passphrase rotation, and hardening stay in the CLI. If the vault is hardened, do writes from a terminal.

**中文**
- 用主口令解锁后，**可视化列出、新建、编辑、删除**条目。
- *编辑*（双击条目）：修改类型 / 账号 / 租户 / 明文字段，增删字段，给条目改名。
- 密码与加密字段**永不显示**——只能覆盖（留空 = 保持现值）。
- 弱密码警告与占位符查看器；与 CLI 共用加密库。
- 边界：`exec`、钥匙串、口令轮换、加固仍由 CLI 提供。库已加固时，写操作请在终端完成。

## ⚠️ Known limitations / 已知限制

**EN**
- **Inline-argument mode** (`pwhide exec -- mysql -u root -p{{db}}`): the password is briefly visible to `ps` while the child runs. Prefer **env injection** (`--env`) or **script-stdin** (`-f`).
- **Windows `cmd.exe`** quoting is a known minefield — prefer PowerShell (`pwsh`).
- **macOS Gatekeeper** may block the first run: `xattr -d com.apple.quarantine pwhide`.
- **Output encoding on Windows**: consoles always render correctly (`WriteConsoleW`). For pipes, pwhide writes UTF-8 in Git Bash / MSYS2 / WSL and the console code page in cmd / PowerShell; force a choice with `PWHIDE_OUTPUT_ENCODING` or `pwhide doctor --output-encoding`. `pwhide doctor` shows the active channel.

**中文**
- **内联参数模式**（`pwhide exec -- mysql -u root -p{{db}}`）下，密码在子进程运行期间 `ps` 短暂可见。推荐优先使用**环境变量注入**（`--env`）或**脚本 stdin**（`-f`）模式。
- **Windows `cmd.exe`** 的引号规则是已知深坑，推荐优先使用 PowerShell（`pwsh`）。
- **macOS Gatekeeper** 首次运行可能被拦截：`xattr -d com.apple.quarantine pwhide`。
- **Windows 输出编码**：真实控制台下始终正确显示（`WriteConsoleW`）。管道场景：Git Bash / MSYS2 / WSL 输出 UTF-8，cmd / PowerShell 按控制台代码页转码；可用 `PWHIDE_OUTPUT_ENCODING` 或 `pwhide doctor --output-encoding` 手工指定。`pwhide doctor` 会显示当前通道。

## 📚 More / 更多文档

- Website / 网站: **https://www.pwhide.com**
- Quick start / 快速上手 · [guide.en.md](https://github.com/harry7988/pwhide/blob/main/docs/guide.en.md) · [guide.zh-CN.md](https://github.com/harry7988/pwhide/blob/main/docs/guide.zh-CN.md)
- AI deployment runbook / AI 部署手册 · [ai-deploy-guide.en.md](https://github.com/harry7988/pwhide/blob/main/docs/ai-deploy-guide.en.md) · [ai-deploy-guide.md](https://github.com/harry7988/pwhide/blob/main/docs/ai-deploy-guide.md)
- Threat model / 威胁模型 · [threat-model.en.md](https://github.com/harry7988/pwhide/blob/main/docs/threat-model.en.md) · [threat-model.md](https://github.com/harry7988/pwhide/blob/main/docs/threat-model.md)
- AI Skill / AI 技能: `skills/pwhide/install.sh`
- License / 许可证: MIT
