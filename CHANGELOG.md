# Changelog / 更新日志

All notable changes to **pwhide**. Each entry is English first, then Chinese.
**pwhide** 的全部重要变更。每条先英文后中文。
Release notes are generated from this file: the GitHub Release for tag `X.Y.Z` shows the `## X.Y.Z` section below.
GitHub Release 的发布说明由本文件生成：标签 `X.Y.Z` 的 Release 取下方 `## X.Y.Z` 段。

## 0.11.0 — 2026-12-22

**English**
- **Edit entries in the GUI** (`PwHide.Gui.exe`, Windows x64): double-click an entry (or *Edit…*) to change its type / username / tenant / plain fields, add or remove fields, overwrite the password, or rename the entry. Passwords and encrypted fields are **never displayed** — they can only be overwritten (leave blank to keep the current value). The name and the encrypted/plain choice of an existing field are fixed; removing an encrypted field asks for confirmation. Creating a *new* entry whose name already exists is now refused (use Edit instead) — it used to silently merge into the existing entry and overwrite its password. If the entry was changed by the CLI while the dialog was open, the GUI warns before overwriting.
- **Windows: UTF-8 terminals no longer garble** (Git Bash / mintty, MSYS2, WSL). When stdout is a pipe, pwhide now looks at the caller's environment (`MSYSTEM`, `WSL_DISTRO_NAME`, or a UTF-8 locale together with `TERM`) and writes UTF-8 instead of transcoding to the console code page — the cause of the mojibake reported on Chinese Windows, where the hidden console code page is 936. Native cmd / PowerShell pipelines keep the previous behavior (console code page), and an explicit `PWHIDE_OUTPUT_ENCODING` / `pwhide doctor --output-encoding` still wins. `pwhide doctor` reports which pipe channel was chosen and why. Reproduced and regression-tested on a real Windows runner with console code page 936 (`scripts/win-encoding-matrix.ps1`).
- `pwhide rename` now refuses a name that is already taken (it used to create two entries with the same name, the second one unreachable) and works for entries that have no password yet; the placeholder hint is printed once instead of twice.
- Release notes are bilingual (English first, then Chinese) and generated from this changelog.
- Tests: 334 — 158 unit + 157 integration + 19 GUI logic tests that run on Windows CI.

**中文**
- **GUI 编辑条目**（`PwHide.Gui.exe`，Windows x64）：双击条目（或点"编辑…"）可修改类型 / 账号 / 租户 / 明文字段，增删字段，覆盖密码，或给条目改名。密码与加密字段**永不显示**——只能覆盖（留空 = 保持现值）。既有字段的字段名与加密/明文属性固定；删除加密字段需确认。*新建*条目撞到已有名字现在会被拒绝（请改用编辑）——原先会静默合并到同名条目并覆盖其密码。编辑期间若该条目被 CLI 改动过，GUI 会在覆盖前提醒。
- **Windows：UTF-8 终端不再乱码**（Git Bash / mintty、MSYS2、WSL）。stdout 为管道时，pwhide 现在根据调用方环境（`MSYSTEM`、`WSL_DISTRO_NAME`，或 UTF-8 区域设置 + `TERM`）直接输出 UTF-8，不再按控制台代码页转码——这正是中文 Windows 上乱码的根因（这类终端的隐藏控制台代码页仍是 936）。cmd / PowerShell 原生管道保持原行为（按控制台代码页转码），显式的 `PWHIDE_OUTPUT_ENCODING` / `pwhide doctor --output-encoding` 仍然优先。`pwhide doctor` 会报告管道通道的选择与判定依据。已在真实 Windows Runner（控制台代码页 936）上复现并固化为回归测试（`scripts/win-encoding-matrix.ps1`）。
- `pwhide rename` 现在拒绝改成已存在的名字（原先会产生两个同名条目，第二个无法访问），并支持尚未设置密码的条目；占位符提示只打印一次（原先打印两次）。
- Release notes 改为中英双语（先英文后中文），由本更新日志生成。
- 测试：334 项——158 单元 + 157 集成 + 19 项在 Windows CI 上运行的 GUI 逻辑测试。

## 0.10.0 — 2026-09-20

**English**
- **Stream forwarding (pipes)**: stdin is forwarded byte-by-byte to the child process (`cat data.sql | pwhide exec -- mysql ...`); output is binary-safe (`gzip -c` works) and still redacted when rules are active; `-f -` reads the script from a pipe (`cat deploy.sh | pwhide exec -f - --shell bash`).
- **stdin-occupied guard**: when stdin is taken by a pipe/file and no passphrase source is available, pwhide now fails with a clear message (keychain / env / passphrase file) instead of swallowing the piped data as the passphrase. **Exit code for this scenario changed from 2 to 3** (passphrase/vault class); `set` with a piped stdin still exits 2 and points to `--password-stdin`.
- Piped data is not substituted (placeholders are resolved in argv / script only) — do not pipe passwords in; the injection path for secrets is the placeholder.

**中文**
- **文件流转发（管道）**：stdin 逐字节转发给子进程（`cat data.sql | pwhide exec -- mysql ...`）；输出二进制安全（`gzip -c` 可用），规则激活时照常脱敏；`-f -` 从管道读脚本（`cat deploy.sh | pwhide exec -f - --shell bash`）。
- **stdin 占用守卫**：stdin 被管道/文件占用且无口令来源时，明确报错指路（钥匙串 / 环境变量 / 口令文件），不再把管道数据当口令吞掉。**该场景退出码由 2 调整为 3**（归入口令/库错误类）；`set` 密码提示遇管道仍为 2（指引 `--password-stdin`）。
- 管道数据不替换占位符（占位符只在 argv / 脚本中替换）——不要把密码管道进来，密码的注入路径是占位符。

## 0.9.0 — 2026-09-07

**English**
- **Windows GUI**: `PwHide.Gui.exe` (WinForms) ships inside `pwhide-win-x64.zip`. Unlock with the master passphrase, then visually list, create, and delete entries; each custom field can be encrypted or plain; weak-password warnings; placeholder viewer. Same vault as the CLI (`~/.pwhide`), always in sync; writes run under the vault file lock.

**中文**
- **Windows 图形界面**：`PwHide.Gui.exe`（WinForms）随 `pwhide-win-x64.zip` 分发。用主口令解锁后，可视化列出、新建、删除条目；每个自定义字段可选加密或明文；弱密码警告；占位符查看器。与 CLI 共用同一加密库（`~/.pwhide`），数据实时同步；写操作在库文件锁下进行。

## 0.8.2 — 2026-09-03

**English**
- Maintenance: CI diagnostics fixes (test log upload instead of a token-dependent push).
**中文**
- 维护：修复 CI 诊断步骤（测试日志改为 artifact 上传）。

## 0.8.1 — 2026-09-03

**English**
- `pwhide doctor` now always reports the keychain status line (it disappeared on Linux without `secret-tool`, which also broke CI).
**中文**
- `pwhide doctor` 无条件报告钥匙串状态行（此前 Linux 无 `secret-tool` 时整行缺失，并导致 CI 失败）。

## 0.8.0 — 2026-09-03

**English**
- **Hidden input hardened**: on Unix the passphrase/password prompt now disables echo through `/dev/tty` + termios and verifies it (fail-closed) — .NET 10's own line editor re-echoed typed characters on some terminals.
- **Per-command help**: every command supports `-h` / `--help` (`pwhide exec -h`), plus `pwhide help <command>`.
- **Step-by-step guidance**: `init` / `set` print the next command to run; the usage screen lists all environment variables.
- **Encoding verified visually** and an illustrated guide (docs/guide.*.md and the website guide page).
**中文**
- **隐藏输入加固**：Unix 下口令/密码提示改为经 `/dev/tty` + termios 关闭回显并回读校验（fail-closed）——.NET 10 自带的行编辑在部分终端会把输入字符回显出来。
- **每命令帮助**：所有命令支持 `-h` / `--help`（如 `pwhide exec -h`），另有 `pwhide help <命令>`。
- **步骤引导**：`init` / `set` 打印下一步命令；用法页列出全部环境变量。
- **编码专项视觉验证**与图文指南（docs/guide.*.md 及网站图解页）。

## 0.7.1 — 2026-09-03

**English**
- Fix: keychain platform names were not translated in English mode on Linux/Windows.
**中文**
- 修复：en 模式下钥匙串平台名在 Linux/Windows 上残留中文。

## 0.7.0 — 2026-09-03

**English**
- **Internationalization**: the CLI now defaults to **English**; switch with `pwhide language en|zh` (or `PWHIDE_LANG`). All messages, usage, `doctor`, and validation errors are bilingual; the website and docs ship in both languages with browser-language detection; `--ph` placeholder delimiters documented.
**中文**
- **国际化**：CLI 默认**英文**；用 `pwhide language en|zh`（或 `PWHIDE_LANG`）切换。全部消息、用法、`doctor`、校验错误均双语；网站与文档双语并按浏览器语言自动选择；补充 `--ph` 占位符定界符文档。

## 0.6.1 — 2026-09-02

**English**
- New first-class command `pwhide verify <name>` — the human verification channel at the same level as `exec`.
**中文**
- 新增与 `exec` 平级的一等命令 `pwhide verify <名>`——人工核验入口。

## 0.6.0 — 2026-09-02

**English**
- **`--verify` human channel**: `pwhide inspect <name> --verify` decrypts and displays the password and fields for your eyes only; `pwhide exec --verify` shows the decrypted injection values and the full command before running and proceeds only on confirmation. Both require a real interactive terminal with a hand-typed master passphrase; redirection, scripts, and AI calls are refused by design.
**中文**
- **`--verify` 人工核验通道**：`pwhide inspect <名> --verify` 解密显示密码与字段，仅供本人核对；`pwhide exec --verify` 在执行前展示解密后的注入值与完整命令，确认后才执行。两者都要求真实交互终端并手输主口令；重定向、脚本与 AI 调用按设计拒绝。

## 0.5.0 — 2026-09-02

**English**
- **Plain fields**: `set` now asks interactively whether each field is sensitive (Enter picks a default from the field name); non-sensitive values such as IPs and protocols can be stored plain (`-pf name=value`) and then appear in `list --json` without unlocking.
- Passwords and field values are trimmed on entry (pastes and pipes often carry stray newlines/spaces).
**中文**
- **明文字段**：`set` 交互式逐字段询问是否敏感（回车按字段名启发式取默认）；IP、协议等非敏感值可存明文（`-pf 名=值`），随后无需解锁即可在 `list --json` 中看到。
- 录入时清除密码与字段值的首尾空白（粘贴/管道极易带入换行与空格）。

## 0.4.1 — 2026-09-02

**English**
- Fix: Windows CI (keychain tests guarded to Unix-only commands).
**中文**
- 修复：Windows CI（钥匙串测试的 Unix 专属命令加平台守卫）。

## 0.4.0 — 2026-09-02

**English**
- **System keychain**: `pwhide keychain set|clear|status` stores the master passphrase in the OS keychain (macOS Keychain / Windows Credential Manager / Linux Secret Service). Afterwards `exec`, `set`, … pick it up automatically — zero interaction, ideal for AI workflows. `PWHIDE_NO_KEYCHAIN=1` bypasses it.
**中文**
- **系统钥匙串**：`pwhide keychain set|clear|status` 把主口令存入系统钥匙串（macOS Keychain / Windows 凭据管理器 / Linux Secret Service）。之后 `exec`、`set` 等命令自动取用——零交互，适合 AI 工作流。`PWHIDE_NO_KEYCHAIN=1` 可临时跳过。

## 0.3.1 — 2026-09-02

**English**
- **Output encoding auto-detection completed**: the channel is chosen by the real handle type — console → `WriteConsoleW` (UTF-16, code-page independent), pipe → session console code page, file → UTF-8; `PWHIDE_OUTPUT_ENCODING` env var.
- **Global fallback**: `pwhide doctor --output-encoding <auto|utf8|utf16|gbk|json>` persists a manual choice for every command (`json` escapes non-ASCII to `\uXXXX`, readable on any terminal).
**中文**
- **输出编码自动适配完整修复**：按句柄真实类型选通道——控制台 → `WriteConsoleW`（UTF-16，与代码页无关）、管道 → 会话控制台代码页、文件 → UTF-8；支持 `PWHIDE_OUTPUT_ENCODING` 环境变量。
- **全局兜底**：`pwhide doctor --output-encoding <auto|utf8|utf16|gbk|json>` 持久化手工指定，对所有命令生效（`json` 把非 ASCII 转义为 `\uXXXX`，任何终端可读）。

## 0.3.0 — 2026-09-02

**English**
- **`exec --ph '#'|'@'`**: switch the placeholder delimiters to `#name#` / `@name@` when `{{ }}` clashes with Helm / Jinja templates; parsing and redaction semantics are identical.
- **Windows Chinese console mojibake fixed**: a real console is written through `WriteConsoleW`; redirected output is UTF-8.
- Website redesign.
**中文**
- **`exec --ph '#'|'@'`**：占位符定界符可切换为 `#名#` / `@名@`，规避 `{{ }}` 与 Helm / Jinja 模板的冲突；解析与脱敏语义完全一致。
- **修复 Windows 中文控制台乱码**：真实控制台经 `WriteConsoleW` 直写；重定向输出恒 UTF-8。
- 官网重设计。

## 0.2.0 — 2026-09-01

**English**
- **Renamed hpass → pwhide**: binary, namespace, environment variables (`HPASS_*` → `PWHIDE_*`), and the vault directory (`~/.hpass` → `~/.pwhide`).
- Docker hardening sandbox: mirror fallback for arm64 apt sources.
**中文**
- **项目更名 hpass → pwhide**：二进制、命名空间、环境变量（`HPASS_*` → `PWHIDE_*`）、库目录（`~/.hpass` → `~/.pwhide`）。
- Docker 加固沙箱：arm64 apt 源不可达时自动回退镜像。

## 0.1.2 — 2026-09-01

**English**
- **Privileged hardening closed**: staged installs (clear protection → atomic overwrite → re-apply), symlink / ownership / inode checks on the elevated path — verified in adversarial Docker runs; 22 review rounds; 187 tests.
**中文**
- **特权加固闭环**：分阶段安装（清保护 → 原子覆盖 → 重新加保护），提权路径上的符号链接 / 属主 / inode 校验——Docker 对抗实测；22 轮评审；187 项测试。

## 0.1.1 — 2026-08-31

**English**
- **Security gates at entry**: weak passwords rejected, echo-probe commands blocked, high-frequency collision warnings, output-surface leak audit.
- Release pipeline fix (tags without a `v` prefix now publish).
**中文**
- **录入侧安全闸**：拒绝弱密码、拦截回显探测、高频碰撞警告、全输出面泄露审计。
- 修复发布流水线（不带 `v` 前缀的标签现在可以发布）。

## 0.1.0 — 2026-08-31

**English**
- Initial release (as **hpass**): encrypted vault (AES-256-GCM + RSA-3072 envelope), placeholder execution engine (inline / env / script-stdin modes), byte-accurate streaming redaction, basic privileged hardening, exit-code contract, AI skill.
**中文**
- 首个版本（当时名为 **hpass**）：加密库（AES-256-GCM + RSA-3072 信封）、占位符执行引擎（内联 / 环境变量 / 脚本 stdin 三模式）、字节级流式脱敏、特权加固基础、退出码契约、AI Skill。
