> English guide | 中文：[guide.zh-CN.md](guide.zh-CN.md)

> **Note**: the CLI UI is English by default (matches this guide). To switch to Chinese: `pwhide language zh` or `export PWHIDE_LANG=zh`.
# pwhide Illustrated Guide: from zero to everyday AI usage

## The problem it solves

Let AI agents (Claude Code / Cursor / any agent) run password-bearing commands without the password ever entering the conversation, logs, or history.

![How it works](images/workflow.png)

After the three steps, the AI's world contains only `{{placeholders}}` and redacted output. Secrets themselves sit encrypted (AES-256-GCM + RSA-3072 envelope) in `~/.pwhide/`, with the master passphrase optionally in the OS keychain.

## Five-minute quick start

![Quick start session](images/quickstart.png)

| Step | Command | Notes |
|---|---|---|
| 1 init | `pwhide init` → `pwhide harden` | set master passphrase; after harden the vault is wholesale-replace only |
| 2 zero-interaction (recommended) | `pwhide keychain set` | store the passphrase in the OS keychain; every command afterwards is interaction-free |
| 3 record credential | `pwhide set prod-db -t database -u root` | hidden password input; each field interactively asked encrypt-or-plain (IP/protocol plain, api_key encrypted) |
| 4 hand it to the AI | `pwhide list --json` + `pwhide exec -- cmd...` | AI reads metadata, writes `{{prod-db}}` |

**AI-side setup** (once): put the visibility contract and placeholder rules into the project's `AGENTS.md`, or install the bundled skill: `skills/pwhide/install.sh`.

## Windows visual GUI (optional)

The win-x64 package contains `PwHide.Gui.exe`: unlock with the master passphrase to **list all entries** (name/type/username/tenant/fields) and **create entries** via a form (password + confirm, per-field encrypt-or-plain, weak-password warning, one-click placeholder view). It shares the same encrypted vault as the CLI — entries created in the GUI are immediately usable with `pwhide exec`, and vice versa.

**Editing entries (0.11.0)**: double-click an entry (or *Edit…*) to change type / username / tenant / plain fields, add or remove fields, rename the entry, or overwrite the password. Passwords and encrypted fields are **never displayed** — they can only be overwritten; leave the new password blank to keep the current one. Existing field names and their encrypted/plain choice are fixed (remove and re-add to change); removing an encrypted field asks for confirmation. Creating a new entry whose name already exists is refused - use Edit instead.

## Stream forwarding (pipes)

```bash
# stdin pipe: the child reads your data byte-for-byte (passphrase must come from keychain/env/file)
cat data.sql | pwhide exec -- mysql -u {{db.user}} -p{{db}} --tee out.sql

# binary-safe output: byte-level pass-through (redaction still scans the stream)
pwhide exec -- gzip -c access.log > access.log.gz

# script from a pipe: -f - reads the script from stdin (add --allow-echo if the script echoes progress alongside a secret placeholder)
cat deploy.sh | pwhide exec -f - --shell bash
```

Note: with stdin occupied by a pipe, the master passphrase cannot be typed interactively (a prompt would consume the pipe) - pwhide fails fast with guidance toward keychain/env/passphrase-file instead of silently eating your data.

## Three execution modes (safest last)

1. **script-stdin (recommended)**: `pwhide exec -f deploy.sh` — placeholders in the script; substitution purely in memory; secrets in neither argv nor environ.
2. **env injection**: `pwhide exec --env prod-db:MYSQL_PWD -- mysql …` — clean argv (Linux ancestors can read /proc).
3. **inline args**: `pwhide exec -- mysql -p{{prod-db}}` — most intuitive, briefly visible to `ps`.

## Human verification: confirm what's stored is right

![verify channel](images/verify-channel.png)

`pwhide verify entry` forces you to type the master passphrase in a real terminal (keychain/env ignored) and decrypts the entry for your eyes only. `pwhide exec --verify` shows the decrypted injection values and the full command before running; declining cancels. The channel **only exists on a real interactive terminal** — redirection or AI invocation is refused by design.

## Windows encoding: why it kept breaking, and the fix

![Windows encoding before/after](images/windows-encoding.png)

**Why it kept breaking**: the Windows console stacks decades of encoding history —

1. cmd's code page is DOS-era OEM (Simplified Chinese = cp936/GBK), not UTF-8;
2. one machine has three decoders: cmd uses OEM, PowerShell 5.1 pipes decode with `[Console]::OutputEncoding` (OEM by default), PowerShell 7 defaults to UTF-8;
3. once output is piped or redirected the rules change entirely: raw bytes go to the consumer, and whoever reads them picks the decoder;
4. old pwhide always wrote UTF-8 into pipes: decoded as GBK it became `鏈?鎵惧埌 vault锛圕:...`; decoded as UTF-16LE it became `pwhide: 睰楨敤›鳦...` (the mojibake samples in the comparison image are computed from real binary output).

**0.7–0.10 auto-adapts** (0.11.0 upgrades the pipe rule, see below): real console → `WriteConsoleW` (codepage-independent); pipe → transcoded by the session console code page; file redirect → UTF-8.

**Git Bash / MSYS2 / WSL (0.11.0)**: these are UTF-8 terminals whose hidden console code page is still 936 on Chinese Windows — the old "pipe → console code page" rule produced GBK and garbled them. pwhide now looks at the caller's environment before transcoding a pipe: `MSYSTEM` (Git Bash / MSYS2), `WSL_DISTRO_NAME`, or a UTF-8 locale together with `TERM` → UTF-8. Native cmd / PowerShell pipelines keep the code-page rule, so `pwhide list | Select-String` still decodes correctly. `pwhide doctor` reports which pipe channel was chosen and why. Reproduced and regression-tested on a real Windows runner (`scripts/win-encoding-matrix.ps1`, console code page 936).

**Fallback** (if auto-detection is still wrong, set it once globally):

```powershell
pwhide doctor                        # diagnostics: current channel/codepage/source
pwhide doctor --output-encoding gbk  # or utf8 / utf16 / json (pure ASCII, cannot mojibake)
# env var: $env:PWHIDE_OUTPUT_ENCODING = "gbk"
```

The byte-level verification report below is produced by the real binary and decoded exactly as each Windows consumer would.

![encoding proof](images/encoding-proof.png)

Repeatable scripts: `python3 scripts/encoding-visual-proof.py <pwhide binary>` (exit 0 = every scenario round-trips byte-perfect); on Windows, `pwsh scripts/win-encoding-matrix.ps1` (console code page 936: Git Bash pipe → UTF-8, PowerShell pipe → code page, override wins).

## Cheat sheet

- unknown placeholder (exit 4): `pwhide list`; the user records with `pwhide set`;
- passphrase errors (exit 3): `pwhide keychain set` or `PWHIDE_PASSPHRASE_FILE`;
- Helm/Jinja template clash: `exec --ph '#'`, write `#db#`;
- timeout 124: add `--timeout`;
- environment self-check: `pwhide doctor`.
