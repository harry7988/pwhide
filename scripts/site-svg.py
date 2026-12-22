#!/usr/bin/env python3
"""官网 SVG 动效生成器：把三块 SVG 回写进 docs/index.html（en）与 docs/zh-CN.html（zh）。

    python3 scripts/site-svg.py          # 生成并回写（幂等）
    python3 scripts/site-svg.py --check  # 只校验：页面内容是否与生成器输出一致（CI/评审用）

生成内容（均由 <!-- xxx:START --> / <!-- xxx:END --> 标记包围，重跑即覆盖）：
  FLOW      "工作原理"动效流程图：AI → pwhide → 子进程，四跳（占位符 → 注入密码 → 原始输出 → 脱敏回占位符）。
            横版（桌面）与竖版（≤680px）两个 SVG，同一套 CSS 动画按各自坐标运动。
  GUIMOCK   Windows GUI"编辑条目"窗口示意：列表 + 编辑对话框（密码/加密字段只显示掩码）。
卡片线描图标直接内联在两页的 .card 里（见 ICONS），不经过标记。

动效约定（与页面入场动效同一口径）：SVG 的静态状态即完整可读——节点、连线、说明文字全部常显；
运动的只有数据包、虚线、脉冲、光标这些叠加层，且全部包在 prefers-reduced-motion:no-preference 内。
连续循环动画不依赖 html.js 门控（看门狗 2.5s 后会移除该类）。
"""
import sys
from pathlib import Path

ROOT = Path(__file__).resolve().parent.parent
PAGES = {"en": ROOT / "docs/index.html", "zh": ROOT / "docs/zh-CN.html"}

ACC, OK, WARN = "var(--acc)", "var(--ok)", "var(--warn)"

# ---------------------------------------------------------------- 文案
T = {
    "en": dict(
        how_title="How the proxy works",
        how_lead="Four hops, one rule: the secret only travels from the vault into the child process. "
                 "Everything the AI writes - and everything it reads back - is a placeholder.",
        nav='<a href="#how">How it works</a>',
        ai_title="AI coding tool", ai_sub="writes commands, sees results", ai_chip="mysql -u root -p{{db}}",
        pw_title="pwhide", pw_sub="encrypted vault - inject - redact", pw_foot="never echoes - never logs",
        tool_title="mysql", tool_sub="child process", tool_chip="-p••••••",
        c1="AI writes placeholders only", c2="pwhide injects the real secret",
        c3="output may echo the secret", c4="redacted back to {{db}} before the AI sees it",
        m1="AI writes placeholders", m2="pwhide injects the secret", m3="output may echo the secret", m4="redacted back to {{db}}",
        legend_a="placeholder - the only thing the AI ever sees",
        legend_b="real secret - travels only from the vault into the child process",
        flow_aria="Data flow: the AI writes a command with a placeholder; pwhide injects the real password and starts the child process; "
                  "the output flows back through pwhide, where the password is replaced by the placeholder before the AI sees it",
        gui_title="Windows GUI", gui_lead="The win-x64 package ships <code>PwHide.Gui.exe</code>. Unlock with the master passphrase, then create, list, edit, and delete entries - same encrypted vault as the CLI, always in sync.",
        gui_li1="<b>Edit without revealing.</b> Type, username, tenant, plain fields and the entry name are editable in place. Passwords and encrypted fields are never displayed - they can only be overwritten (leave blank to keep).",
        gui_li2="<b>Guard rails.</b> Weak-password warnings, a new entry whose name already exists is refused, confirmation before removing an encrypted field or renaming, and a warning if the CLI changed the entry while the dialog was open.",
        gui_li3="<b>Boundary.</b> <code>exec</code>, keychain, rotation and hardening stay in the CLI.",
        btn_new="New entry…", btn_edit="Edit…", btn_del="Delete", btn_ph="Placeholders", btn_ref="Refresh", btn_lang="English",
        col_name="name", col_type="type", col_user="user", col_tenant="tenant", col_fields="fields (plain / encrypted)",
        dlg_title="Edit entry - db", f_type="type", f_user="user", f_pw="new password",
        pw_hint="(blank = keep - never shown)", fld_plain="host = 127.0.0.1", fld_enc="api_key = ••••••",
        fld_plain_tag="plain - editable", fld_enc_tag="encrypted - type to replace",
        btn_save="Save", btn_cancel="Cancel",
        gui_aria="pwhide GUI: the entry list with an edit dialog open. Plain fields show their value; "
                 "the password and encrypted fields only show masking dots",
        tests="334 tests (unit + integration + GUI logic)",
    ),
    "zh": dict(
        how_title="代理是怎么工作的",
        how_lead="四跳，一条规则：密码只从加密库流向子进程。AI 写下的一切、读回的一切，都只有占位符。",
        nav='<a href="#how">工作原理</a>',
        ai_title="AI 编程工具", ai_sub="写命令、看结果", ai_chip="mysql -u root -p{{db}}",
        pw_title="pwhide", pw_sub="加密库 · 注入 · 脱敏", pw_foot="不回显 · 不落日志",
        tool_title="mysql", tool_sub="子进程", tool_chip="-p••••••",
        c1="AI 只写占位符", c2="pwhide 注入真实密码", c3="输出可能带出密码", c4="脱敏回 {{db}}，AI 读到的只有占位符",
        m1="AI 只写占位符", m2="pwhide 注入密码", m3="输出可能带出密码", m4="脱敏回 {{db}}",
        legend_a="占位符——AI 唯一能看到的东西",
        legend_b="真实密码——只从加密库流向子进程",
        flow_aria="数据流：AI 写下带占位符的命令；pwhide 注入真实密码并启动子进程；输出经 pwhide 流回，"
                  "其中的密码被替换回占位符后 AI 才能看到",
        gui_title="Windows 图形界面", gui_lead="win-x64 包内置 <code>PwHide.Gui.exe</code>：用主口令解锁后，新建、列出、编辑、删除条目——与 CLI 共用同一加密库，数据实时同步。",
        gui_li1="<b>编辑不泄密。</b>类型、账号、租户、明文字段与条目名可直接修改；密码与加密字段永不显示，只能覆盖（留空 = 保持不变）。",
        gui_li2="<b>护栏。</b>弱密码警告；新建重名拒绝；删除加密字段、改名前确认；编辑期间条目被 CLI 改动会提醒。",
        gui_li3="<b>边界。</b><code>exec</code>、钥匙串、口令轮换、加固仍由 CLI 提供。",
        btn_new="新建条目…", btn_edit="编辑…", btn_del="删除", btn_ph="占位符", btn_ref="刷新", btn_lang="English",
        col_name="名称", col_type="类型", col_user="账号", col_tenant="租户", col_fields="字段（明文 / 加密）",
        dlg_title="编辑条目 - db", f_type="类型", f_user="账号", f_pw="新密码",
        pw_hint="（留空 = 保持，永不显示）", fld_plain="host = 127.0.0.1", fld_enc="api_key = ••••••",
        fld_plain_tag="明文 · 可编辑", fld_enc_tag="加密 · 输入即覆盖",
        btn_save="保存", btn_cancel="取消",
        gui_aria="pwhide 图形界面：条目列表与打开的编辑对话框。明文字段显示现值；密码与加密字段只显示掩码圆点",
        tests="334 项测试（单元 + 集成 + GUI 逻辑）",
    ),
}

# ---------------------------------------------------------------- CSS（两页共用；追加在"入场动效"注释块之前）
CSS_MARKER = "/* ============ 入场动效（html.js 门控 + 看门狗，任何环境内容必可见） ============ */"
CSS = """/* ============ SVG 动效（内容驱动：原理流程图 / 卡片线描图标 / GUI 窗口示意） ============
   约定同入场动效：SVG 的静态状态即完整可读（节点、连线、文字常显）；运动的只有数据包、虚线、
   脉冲、光标等叠加层。连续循环只受 prefers-reduced-motion 约束（不依赖 html.js——看门狗 2.5s 后会移除它）；
   一次性描线受 html.js 门控，看门狗兜底。 */
.flow-wrap{max-width:880px;margin:0 auto}
.flow{display:block;width:100%;height:auto}
.flow-v{display:none}
@media(max-width:680px){.flow-h{display:none}.flow-v{display:block}}
.flow .node{fill:rgba(19,29,49,.58);stroke:var(--line);stroke-width:1}
.flow .node-hot{fill:rgba(56,189,248,.06);stroke:rgba(56,189,248,.36)}
.flow .t{fill:var(--text);font-size:15px;font-weight:650}
.flow .s{fill:var(--muted);font-size:12.5px}
.flow .m{font-family:var(--mono);font-size:13px;font-weight:600}
.flow .cy{fill:var(--acc)}.flow .wa{fill:var(--warn)}.flow .ok{fill:var(--ok)}
.flow .chip{fill:rgba(56,189,248,.08);stroke:rgba(56,189,248,.22);stroke-width:1}
.flow .chip-w{fill:rgba(251,191,36,.07);stroke:rgba(251,191,36,.28);stroke-width:1}
.flow .wire{fill:none;stroke:rgba(151,178,216,.30);stroke-width:1.5}
.flow .head{fill:rgba(151,178,216,.55)}
.flow .cap{fill:var(--muted);font-size:12.5px}
.flow .badge{fill:rgba(11,18,32,.9);stroke:rgba(56,189,248,.45);stroke-width:1}
.flow .num{font-family:var(--mono);font-size:11px;font-weight:700;fill:var(--acc)}
.flow .lock{stroke:var(--acc);stroke-width:2.2;fill:none;stroke-linecap:round;stroke-linejoin:round}
.flow .pk{opacity:0}
.flow .pk rect{fill:#0b1220;stroke:var(--acc);stroke-width:1.3}
.flow .pk text{fill:var(--acc);font-family:var(--mono);font-size:12.5px;font-weight:700}
.flow .pk.sec rect{stroke:var(--warn)}
.flow .pk.sec text{fill:var(--warn)}
.flow-legend{margin-top:18px;color:var(--muted);font-size:13.5px;text-align:center}
.flow-legend .lg{font-family:var(--mono);font-size:12.5px;padding:2px 8px;border-radius:6px;margin:0 2px}
.flow-legend .lg-a{color:var(--acc);background:rgba(56,189,248,.08);border:1px solid rgba(56,189,248,.2)}
.flow-legend .lg-b{color:var(--warn);background:rgba(251,191,36,.07);border:1px solid rgba(251,191,36,.25)}
@media (prefers-reduced-motion:no-preference){
  .flow .wire.hot{stroke:rgba(56,189,248,.42);stroke-dasharray:5 8;animation:flowdash 1.1s linear infinite}
  .flow .wire.hot.back{stroke:rgba(251,191,36,.42);animation-direction:reverse}
  .flow .pk1{animation:fh1 6.5s linear infinite}
  .flow .pk2{animation:fh2 6.5s linear infinite}
  .flow .pk3{animation:fh3 6.5s linear infinite}
  .flow .pk4{animation:fh4 6.5s linear infinite}
  .flow-v .pk1{animation-name:fv1}.flow-v .pk2{animation-name:fv2}
  .flow-v .pk3{animation-name:fv3}.flow-v .pk4{animation-name:fv4}
  .flow .lockg{animation:lockpulse 6.5s ease-in-out infinite;transform-origin:440px 97px}
  .flow-v .lockg{transform-origin:317px 279px}
  .flow .rundot{animation:rundot 6.5s linear infinite;transform-origin:center}
  @keyframes flowdash{to{stroke-dashoffset:-13}}
  @keyframes fh1{0%,2%{opacity:0;transform:translate(204px,132px)}6%{opacity:1}19%{opacity:1;transform:translate(342px,132px)}23%,100%{opacity:0;transform:translate(342px,132px)}}
  @keyframes fh2{0%,24%{opacity:0;transform:translate(538px,132px)}28%{opacity:1}41%{opacity:1;transform:translate(676px,132px)}45%,100%{opacity:0;transform:translate(676px,132px)}}
  @keyframes fh3{0%,46%{opacity:0;transform:translate(676px,200px)}50%{opacity:1}63%{opacity:1;transform:translate(538px,200px)}67%,100%{opacity:0;transform:translate(538px,200px)}}
  @keyframes fh4{0%,68%{opacity:0;transform:translate(342px,200px)}72%{opacity:1}85%{opacity:1;transform:translate(204px,200px)}89%,100%{opacity:0;transform:translate(204px,200px)}}
  @keyframes fv1{0%,2%{opacity:0;transform:translate(74px,112px)}6%{opacity:1}19%{opacity:1;transform:translate(74px,250px)}23%,100%{opacity:0;transform:translate(74px,250px)}}
  @keyframes fv2{0%,24%{opacity:0;transform:translate(74px,354px)}28%{opacity:1}41%{opacity:1;transform:translate(74px,492px)}45%,100%{opacity:0;transform:translate(74px,492px)}}
  @keyframes fv3{0%,46%{opacity:0;transform:translate(286px,492px)}50%{opacity:1}63%{opacity:1;transform:translate(286px,354px)}67%,100%{opacity:0;transform:translate(286px,354px)}}
  @keyframes fv4{0%,68%{opacity:0;transform:translate(286px,250px)}72%{opacity:1}85%{opacity:1;transform:translate(286px,112px)}89%,100%{opacity:0;transform:translate(286px,112px)}}
  @keyframes lockpulse{0%,18%{transform:scale(1)}22%{transform:scale(1.16)}27%{transform:scale(1)}64%{transform:scale(1)}68%{transform:scale(1.16)}73%,100%{transform:scale(1)}}
  @keyframes rundot{0%,43%{opacity:.25;transform:scale(1)}46%{opacity:1;transform:scale(1.3)}49%{opacity:.25;transform:scale(1)}52%{opacity:1;transform:scale(1.3)}55%{opacity:.25;transform:scale(1)}58%{opacity:1;transform:scale(1.3)}61%{opacity:.25;transform:scale(1)}64%{opacity:1;transform:scale(1.3)}67%,100%{opacity:.25;transform:scale(1)}}
}
/* 卡片线描图标：默认即画好；html.js 下随区块入场描线（看门狗移除 html.js 后自动回到画好状态） */
.card .ico{width:28px;height:28px;display:block;margin-bottom:12px;fill:none;stroke:var(--acc);stroke-width:1.6;stroke-linecap:round;stroke-linejoin:round}
@media (prefers-reduced-motion:no-preference){
  html.js .reveal .ico .dash{stroke-dasharray:120;stroke-dashoffset:120;transition:stroke-dashoffset 1.5s var(--ease) .25s}
  html.js .reveal.in .ico .dash{stroke-dashoffset:0}
}
/* GUI 窗口示意 */
/* hero 网格列用 minmax(0,1fr)：隐式 auto 列会按内容最小宽度（终端 pre 长行）撑开，
   窄屏下标题与终端被裁出视口（既有缺陷）。minmax(0,·) 让列不超过容器，终端体改为自身横向滚动 */
.hero-grid{grid-template-columns:minmax(0,1fr)}
.hero-grid > *{min-width:0}
@media(min-width:1020px){.hero-grid{grid-template-columns:minmax(0,1.02fr) minmax(0,1fr)}}
.gui-grid{display:grid;gap:40px;align-items:center;grid-template-columns:minmax(0,1fr)}   /* 同 hero：不让定宽的示意把整列撑出视口 */
@media(min-width:960px){.gui-grid{grid-template-columns:minmax(0,1fr) minmax(0,1.15fr)}}
.gui-wrap{min-width:0}
.gui{display:block;width:100%;height:auto}
/* 窄屏：窗口示意保持可读字号，容器内横向滚动（整体缩放会把 11.5px 字压到 7px） */
@media(max-width:680px){.gui-wrap{overflow-x:auto;border-radius:var(--r)}.gui{min-width:500px}}
.gui .win{fill:rgba(9,14,26,.86);stroke:var(--line);stroke-width:1}
.gui .bar{fill:rgba(255,255,255,.03)}
.gui .t{fill:var(--text);font-size:12.5px;font-weight:600}
.gui .s{fill:var(--muted);font-size:11.5px}
.gui .m{font-family:var(--mono);font-size:11.5px}
.gui .hdr{fill:rgba(255,255,255,.035)}
.gui .btn{fill:rgba(255,255,255,.03);stroke:var(--line);stroke-width:1}
.gui .btn-hot{fill:rgba(56,189,248,.14);stroke:rgba(56,189,248,.55);stroke-width:1}
.gui .sel{fill:rgba(56,189,248,.10)}
.gui .line{stroke:var(--line-soft);stroke-width:1}
.gui .dlg{fill:rgba(12,20,36,.97);stroke:rgba(56,189,248,.5);stroke-width:1.2}
.gui .box{fill:rgba(255,255,255,.03);stroke:var(--line);stroke-width:1}
.gui .hint{fill:#6f84a3;font-style:italic}
.gui .cy{fill:var(--acc)}.gui .wa{fill:var(--warn)}.gui .ok{fill:var(--ok)}
.gui .caret{fill:var(--acc)}
@media (prefers-reduced-motion:no-preference){
  .gui .caret{animation:blink 1.1s steps(1) infinite}
  .gui .editbtn{animation:editpulse 4.8s ease-in-out infinite}
  .gui .sel{animation:selsweep 4.8s ease-in-out infinite;transform-origin:center}
  @keyframes editpulse{0%,12%,100%{stroke:rgba(56,189,248,.55)}6%{stroke:rgba(56,189,248,1);fill:rgba(56,189,248,.3)}}
  @keyframes selsweep{0%,100%{fill:rgba(56,189,248,.10)}50%{fill:rgba(56,189,248,.17)}}
}
"""


# ---------------------------------------------------------------- SVG helpers
def esc(s: str) -> str:
    return s.replace("&", "&amp;").replace("<", "&lt;").replace(">", "&gt;")


def text(x, y, s, cls="", anchor="middle"):
    a = f' text-anchor="{anchor}"' if anchor != "start" else ""
    c = f' class="{cls}"' if cls else ""
    return f'<text x="{x}" y="{y}"{c}{a}>{esc(s)}</text>'


def chip(x, y, w, h, label, cls_text, cls_chip="chip"):
    """居中的胶囊标签：x 为中心。"""
    return (f'<rect class="{cls_chip}" x="{x - w / 2:g}" y="{y}" width="{w:g}" height="{h:g}" rx="7"/>'
            + text(x, y + h / 2 + 4.5, label, cls_text))


def badge(x, y, n):
    return f'<circle class="badge" cx="{x}" cy="{y}" r="9"/>' + text(x, y + 4, str(n), "num")


def packet(n, x, y, label, sec=False):
    w = 62 if len(label) <= 8 else 74
    return (f'<g class="pk pk{n}{" sec" if sec else ""}" transform="translate({x} {y})">'
            f'<rect x="{-w / 2:g}" y="-14" width="{w:g}" height="28" rx="8"/>'
            + text(0, 4.5, label, "") + '</g>')


def lock(cx, top, scale=1.0):
    """挂锁图标：cx 为中心，top 为锁体上沿。scale=1 时锁体 28×22。"""
    bw, bh = 28 * scale, 22 * scale
    x0, x1 = cx - bw / 2, cx + bw / 2
    r = 9 * scale
    return (f'<g class="lockg"><rect class="lock" x="{x0:g}" y="{top:g}" width="{bw:g}" height="{bh:g}" rx="{5 * scale:g}"/>'
            f'<path class="lock" d="M{x0 + 5 * scale:g} {top:g} v{-4 * scale:g} a{r:g} {r:g} 0 0 1 {bw - 10 * scale:g} 0 v{4 * scale:g}"/>'
            f'<path class="lock" d="M{cx:g} {top + 8 * scale:g} v{5 * scale:g}"/></g>')


def flow_h(t):
    """横版（桌面）：AI → pwhide → 子进程；上线为命令流，下线为输出回流。"""
    s = ['<svg class="flow flow-h" viewBox="0 0 880 330" role="img" aria-label="%s">' % esc(t["flow_aria"])]
    # 连线（先画，节点压在上面）
    s.append('<path class="wire hot" d="M204 132H333"/><path class="wire hot" d="M538 132H667"/>')
    s.append('<path class="wire hot back" d="M676 200H547"/><path class="wire hot back" d="M342 200H213"/>')
    for pts in ("342,132 333,127.5 333,136.5", "676,132 667,127.5 667,136.5", "538,200 547,195.5 547,204.5", "204,200 213,195.5 213,204.5"):
        s.append(f'<polygon class="head" points="{pts}"/>')
    # 说明 + 序号
    s.append(text(273, 54, t["c1"], "cap") + text(607, 54, t["c2"], "cap"))
    s.append(text(273, 284, t["c4"], "cap") + text(607, 284, t["c3"], "cap"))
    for x, y, n in ((273, 116, 1), (607, 116, 2), (607, 216, 3), (273, 216, 4)):
        s.append(badge(x, y, n))
    # 节点：AI
    s.append('<rect class="node" x="8" y="98" width="196" height="134" rx="14"/>')
    s.append(text(106, 128, t["ai_title"], "t") + text(106, 148, t["ai_sub"], "s"))
    s.append(chip(106, 162, 176, 26, t["ai_chip"], "m cy"))
    # 节点：pwhide
    s.append('<rect class="node node-hot" x="342" y="66" width="196" height="198" rx="14"/>')
    s.append(lock(440, 86))
    s.append(text(440, 146, t["pw_title"], "t") + text(440, 166, t["pw_sub"], "s"))
    s.append(chip(400, 182, 72, 26, "{{db}}", "m cy"))
    s.append(text(440, 199, "→", "s"))
    s.append(chip(480, 182, 72, 26, "••••••", "m wa", "chip-w"))
    s.append(text(440, 238, t["pw_foot"], "s"))
    # 节点：子进程
    s.append('<rect class="node" x="676" y="98" width="196" height="134" rx="14"/>')
    s.append('<circle class="ok rundot" cx="858" cy="114" r="4"/>')
    s.append(text(774, 128, t["tool_title"], "t") + text(774, 148, t["tool_sub"], "s"))
    s.append(chip(774, 162, 96, 26, t["tool_chip"], "m wa", "chip-w"))
    # 数据包（最上层）
    s.append(packet(1, 204, 132, "{{db}}"))
    s.append(packet(2, 538, 132, "••••••", sec=True))
    s.append(packet(3, 676, 200, "••••••", sec=True))
    s.append(packet(4, 342, 200, "{{db}}"))
    s.append('</svg>')
    return "\n".join(s)


def flow_v(t):
    """竖版（≤680px）：AI ↓ pwhide ↓ 子进程；左线下行（命令），右线上行（输出）。"""
    s = ['<svg class="flow flow-v" viewBox="0 0 360 604" role="img" aria-label="%s">' % esc(t["flow_aria"])]
    s.append('<path class="wire hot" d="M74 112V241"/><path class="wire hot" d="M74 354V483"/>')
    s.append('<path class="wire hot back" d="M286 492V363"/><path class="wire hot back" d="M286 250V121"/>')
    for pts in ("74,250 69.5,241 78.5,241", "74,492 69.5,483 78.5,483", "286,354 281.5,363 290.5,363", "286,112 281.5,121 290.5,121"):
        s.append(f'<polygon class="head" points="{pts}"/>')
    # 说明（两线之间的中栏，宽度约 190）
    s.append(text(180, 168, t["m1"], "cap") + text(180, 196, t["m4"], "cap"))
    s.append(text(180, 410, t["m2"], "cap") + text(180, 438, t["m3"], "cap"))
    s.append(badge(74, 181, 1) + badge(286, 181, 4) + badge(74, 423, 2) + badge(286, 423, 3))
    # 节点：AI
    s.append('<rect class="node" x="20" y="8" width="320" height="104" rx="14"/>')
    s.append(text(180, 38, t["ai_title"], "t") + text(180, 58, t["ai_sub"], "s"))
    s.append(chip(180, 68, 176, 26, t["ai_chip"], "m cy"))
    # 节点：pwhide
    s.append('<rect class="node node-hot" x="20" y="250" width="320" height="104" rx="14"/>')
    s.append(lock(317, 272, scale=0.75))
    s.append(text(180, 280, t["pw_title"], "t") + text(180, 300, t["pw_sub"], "s"))
    s.append(chip(136, 318, 72, 26, "{{db}}", "m cy"))
    s.append(text(180, 335, "→", "s"))
    s.append(chip(224, 318, 72, 26, "••••••", "m wa", "chip-w"))
    # 节点：子进程
    s.append('<rect class="node" x="20" y="492" width="320" height="104" rx="14"/>')
    s.append('<circle class="ok rundot" cx="322" cy="508" r="4"/>')
    s.append(text(180, 522, t["tool_title"], "t") + text(180, 542, t["tool_sub"], "s"))
    s.append(chip(180, 552, 96, 26, t["tool_chip"], "m wa", "chip-w"))
    s.append(packet(1, 74, 112, "{{db}}"))
    s.append(packet(2, 74, 354, "••••••", sec=True))
    s.append(packet(3, 286, 492, "••••••", sec=True))
    s.append(packet(4, 286, 250, "{{db}}"))
    s.append('</svg>')
    return "\n".join(s)


def flow_block(t):
    return (f'<div class="flow-wrap">\n{flow_h(t)}\n{flow_v(t)}\n</div>\n'
            f'<p class="flow-legend"><span class="lg lg-a">{{{{db}}}}</span> {esc(t["legend_a"])}'
            f'<span style="display:inline-block;width:22px"></span>'
            f'<span class="lg lg-b">••••••</span> {esc(t["legend_b"])}</p>')


def tw(label, cjk):
    """按字符估算文本宽度（px）：ASCII 约 0.58em，CJK 约 1em；用于按钮/列宽。"""
    return sum(1.0 if ord(ch) > 0x2E7F else 0.58 for ch in label)


def gui_mock(t):
    cjk = t is T["zh"]
    f = 11.5  # 按钮/列表字号
    s = [f'<svg class="gui" viewBox="0 0 560 336" role="img" aria-label="{esc(t["gui_aria"])}">']
    # 窗口 + 标题栏
    s.append('<rect class="win" x="4" y="4" width="552" height="328" rx="12"/>')
    s.append('<path class="bar" d="M4 40v-24a12 12 0 0 1 12-12h528a12 12 0 0 1 12 12v24z"/>')
    for cx, col in ((24, "#ff5f57"), (42, "#febc2e"), (60, "#28c840")):
        s.append(f'<circle cx="{cx}" cy="22" r="5.5" fill="{col}"/>')
    s.append(text(280, 26.5, "pwhide", "s"))
    s.append('<path class="line" d="M4 40h552M4 72h552M4 94h552M4 124h552M4 154h552M4 184h552"/>')
    s.append('<rect class="hdr" x="4" y="72" width="552" height="22"/>')
    # 工具栏按钮
    x = 14
    for label, hot, cls in ((t["btn_new"], False, ""), (t["btn_edit"], True, " editbtn"), (t["btn_del"], False, ""),
                            (t["btn_ph"], False, ""), (t["btn_ref"], False, ""), (t["btn_lang"], False, "")):
        w = round(tw(label, cjk) * f + 18)
        s.append(f'<rect class="{"btn-hot" if hot else "btn"}{cls}" x="{x}" y="47" width="{w}" height="20" rx="5"/>')
        s.append(text(x + w / 2, 61, label, "s cy" if hot else "s"))
        x += w + 8
    # 列表：表头 + 4 行（首行选中）
    cols = (16, 132, 212, 300, 386)
    for cx, label in zip(cols, (t["col_name"], t["col_type"], t["col_user"], t["col_tenant"], t["col_fields"])):
        s.append(text(cx, 87, label, "s", "start"))
    rows = (("db", "database", "root", "prod", "host=127.0.0.1 / api_key"),
            ("ssh-box", "ssh", "ec2-user", "-", "-"),
            ("registry", "docker", "ci-bot", "prod", "registry=ghcr.io/x"),
            ("clickhouse", "database", "default", "-", "host / api_key"))
    s.append('<rect class="sel" x="5" y="95" width="550" height="29" rx="4"/>')
    for i, row in enumerate(rows):
        y = 113 + i * 30
        for j, (cx, val) in enumerate(zip(cols, row)):
            s.append(text(cx, y, val, "t" if j == 0 else ("m" if j == 4 else "s"), "start"))
    # 编辑对话框（常显）：密码与加密字段只有掩码
    s.append('<rect class="dlg" x="150" y="112" width="320" height="204" rx="12"/>')
    s.append(text(164, 134, t["dlg_title"], "t", "start"))
    for y, label, val, cls in ((146, t["f_type"], "database", "s"), (174, t["f_user"], "root", "s")):
        s.append(text(164, y + 15, label, "s", "start"))
        s.append(f'<rect class="box" x="250" y="{y}" width="204" height="22" rx="4"/>')
        s.append(text(258, y + 15, val, cls, "start"))
    s.append(text(164, 231, t["f_pw"], "s", "start"))
    s.append('<rect class="box" x="250" y="216" width="204" height="22" rx="4"/>')
    s.append(text(272, 231, t["pw_hint"], "m hint", "start"))
    s.append(f'<rect class="caret" x="258" y="220" width="7" height="13"/>')
    s.append(text(164, 262, t["fld_plain"], "m ok", "start") + text(454, 262, t["fld_plain_tag"], "s", "end"))
    s.append(text(164, 284, t["fld_enc"], "m wa", "start") + text(454, 284, t["fld_enc_tag"], "s", "end"))
    # 保存 / 取消
    ws, wc = round(tw(t["btn_save"], cjk) * 12 + 20), round(tw(t["btn_cancel"], cjk) * 12 + 20)
    s.append(f'<rect class="btn" x="{402 - ws - 8 - wc}" y="294" width="{wc}" height="20" rx="5"/>')
    s.append(text(402 - ws - 8 - wc / 2, 308, t["btn_cancel"], "s"))
    s.append(f'<rect class="btn-hot" x="{402 - ws}" y="294" width="{ws}" height="20" rx="5"/>')
    s.append(text(402 - ws / 2, 308, t["btn_save"], "s cy"))
    s.append('</svg>')
    return "\n".join(s)


# ---------------------------------------------------------------- 卡片线描图标
ICONS = {
    "b1": '<path class="dash" d="M3 12c2.6-4.2 5.6-6.3 9-6.3s6.4 2.1 9 6.3c-2.6 4.2-5.6 6.3-9 6.3S5.6 16.2 3 12z"/>'
          '<circle class="dash" cx="12" cy="12" r="2.6"/><path class="dash" d="M4.5 19.5 19.5 4.5"/>',
    "b2": '<path class="dash" d="M4 20V9.5a2.2 2.2 0 0 1 4.4 0V20M9.8 20V6a2.2 2.2 0 0 1 4.4 0v14M15.6 20V9.5a2.2 2.2 0 0 1 4.4 0V20M3 14.2h18"/>',
    "b3": '<rect class="dash" x="4.5" y="10.5" width="15" height="10" rx="2.5"/>'
          '<path class="dash" d="M8 10.5V7a4 4 0 0 1 8 0v3.5M12 14.6v2.4"/>',
    "b4": '<path class="dash" d="M4 12h5M9 12c4 0 3.2-6 10.5-6M9 12c4 0 3.2 6 10.5 6M9 12h11"/>'
          '<path class="dash" d="M17.4 3.6 19.6 6l-2.2 2.4M17.4 9.6 19.6 12l-2.2 2.4M17.4 15.6 19.6 18l-2.2 2.4"/>',
    "b5": '<rect class="dash" x="3" y="5" width="18" height="14" rx="2.5"/><circle class="dash" cx="8.5" cy="10.8" r="2"/>'
          '<path class="dash" d="M5.7 16c.5-1.8 1.6-2.7 2.8-2.7s2.3.9 2.8 2.7M13.8 9.5h4.7M13.8 13h4.7"/>',
    "b6": '<circle class="dash" cx="12" cy="12" r="8.5"/><path class="dash" d="m8 12.4 2.8 2.8 5.5-5.8"/>',
}


# ---------------------------------------------------------------- 页面补丁
def replace_section(html: str, id_attr: str, new: str) -> str:
    """把 <section … id_attr …> 到其 </section>（含）整体替换为 new。"""
    a = html.index(f"<section {id_attr}")
    b = html.index("</section>", a) + len("</section>")
    return html[:a] + new + html[b:]


def block(start, end, inner):
    return f"<!-- {start}:START -->\n{inner}\n<!-- {end}:END -->"


def patch(lang: str, html: str) -> str:
    t = T[lang]
    # 1) CSS：放在标记块内，每次重跑整体覆盖（生成器里的样式改动才会落到页面）
    css_all = "/* SITE-SVG:START */\n" + CSS + GUI_POINTS_CSS + NAV_CSS + "/* SITE-SVG:END */\n"
    cs, ce = "/* SITE-SVG:START */", "/* SITE-SVG:END */\n"
    if cs not in html:
        assert CSS_MARKER in html, "CSS marker missing"
        html = html.replace(CSS_MARKER, css_all + CSS_MARKER, 1)
    else:
        i = html.index(cs)
        j = html.index(ce, i) + len(ce)
        html = html[:i] + css_all + html[j:]
    # 早期版本写入过一份不带标记的生成 CSS：它不受标记块管理、--check 也看不见（删规则时会残留生效）——清掉
    banner = "/* ============ SVG 动效"
    if html.count(banner) > 1:
        first = html.index(banner)
        start = html.index(cs)
        assert first < start, "stray generated CSS after the marked block?"
        html = html[:first] + html[start:]
    assert html.count(banner) == 1 and html.count(cs) == 1, "generated CSS must live exactly once, inside its marker block"
    # 2) 导航加"工作原理"
    nav_old = '<a href="#features">'
    if t["nav"] not in html:
        assert nav_old in html
        html = html.replace(nav_old, t["nav"] + nav_old, 1)
    # 3) "工作原理"与"GUI"两个 <section> 由生成器完整托管：标题、文案、SVG 都在标记块内，标记块之外不留任何
    #    生成内容（否则文案改动落不到页面，--check 也看不见）。重跑即整体覆盖。
    how_sec = block("HOWSEC", "HOWSEC",
                    '<section id="how" class="reveal">\n  <div class="wrap">\n    <h2>%s</h2>\n    <p class="lead">%s</p>\n    %s\n  </div>\n</section>'
                    % (esc(t["how_title"]), t["how_lead"], flow_block(t)))
    gui_sec = block("GUISEC", "GUISEC",
                    '<section id="gui" class="reveal">\n  <div class="wrap">\n    <h2>%s</h2>\n    <p class="lead">%s</p>\n'
                    '    <div class="gui-grid">\n      <div>\n        <ul class="gui-points">\n          <li>%s</li>\n          <li>%s</li>\n          <li>%s</li>\n        </ul>\n      </div>\n'
                    '      <div class="gui-wrap">\n%s\n      </div>\n    </div>\n  </div>\n</section>'
                    % (esc(t["gui_title"]), t["gui_lead"], t["gui_li1"], t["gui_li2"], t["gui_li3"], gui_mock(t)))
    if "<!-- HOWSEC:START -->" not in html:
        if 'id="how"' in html:       # 迁移：早期版本只托管了区块内部的 SVG
            html = replace_section(html, 'id="how"', how_sec + "\n")
        else:
            assert "</header>\n" in html
            html = html.replace("</header>\n", "</header>\n\n" + how_sec + "\n", 1)
    if "<!-- GUISEC:START -->" not in html:
        if 'id="gui"' in html:       # 迁移：同上
            html = replace_section(html, 'id="gui"', gui_sec + "\n")
        else:
            # 原 #ai 小节里塞着 "<h2>GUI</h2><p class=lead>…</p><h2>AI 契约</h2>…"：把 GUI 部分拆成独立区块
            a = html.index('<section id="ai" class="reveal">')
            first_lead_end = html.index("</p>", html.index('<p class="lead">', a)) + len("</p>")
            h2_ai = html.index("<h2>", first_lead_end)          # 第二个 h2：AI 契约小节起点
            end = html.index("</section>", h2_ai) + len("</section>")
            rest = html[h2_ai:end]
            html = html[:a] + gui_sec + "\n\n" + '<section id="ai" class="reveal">\n  <div class="wrap">\n    ' + rest + "\n" + html[end:]
    # 4b) 文案修正（幂等）：质量卡片的测试数/评审轮数；英文页残留的中文标点与中文版链接
    import re
    html, n = re.subn(r'(<div class="card glass b6"><svg.*?</svg><h3>[^<]*</h3><p>)[^,，]*?([,，])',
                      lambda m: m.group(1) + t["tests"] + m.group(2), html, count=1, flags=re.S)
    assert n == 1, "quality card not found"
    if "30+ rounds of 3-agent" not in html and "30+ 轮 3-Agent" not in html:
        html, n = re.subn(r'(</svg><h3>[^<]*</h3><p>[^<]*?)\d+ rounds of 3-agent', lambda m: m.group(1) + "30+ rounds of 3-agent", html, count=1)
        html, n2 = re.subn(r'(</svg><h3>[^<]*</h3><p>[^<]*?)\d+ 轮 3-Agent', lambda m: m.group(1) + "30+ 轮 3-Agent", html, count=1)
        assert n + n2 == 1, "review rounds not found"
    if lang == "en":
        html = html.replace('blob/main/docs/threat-model.md" target="_blank" rel="noopener">threat-model.md</a>。</p>',
                            'blob/main/docs/threat-model.en.md" target="_blank" rel="noopener">threat-model.en.md</a>.</p>')
    # 5) 卡片图标（幂等）
    for cls, icon in ICONS.items():
        tag = f'<div class="card glass {cls}"><h3>'
        if f'<div class="card glass {cls}"><svg' not in html:
            assert tag in html, tag
            html = html.replace(tag, f'<div class="card glass {cls}"><svg class="ico" viewBox="0 0 24 24" aria-hidden="true">{icon}</svg><h3>', 1)
    return html


NAV_CSS = """/* 导航在窄桌面下容不下全部链接：先收起本页新增的"工作原理"（页面顺序上它就在首屏下方） */
@media(max-width:900px){nav .links a[href="#how"]{display:none}}
"""

GUI_POINTS_CSS = """.gui-points{list-style:none;display:grid;gap:14px;color:var(--muted);font-size:14.5px}
.gui-points li{padding-left:18px;position:relative}
.gui-points li::before{content:"";position:absolute;left:0;top:.72em;width:7px;height:7px;border-radius:50%;background:var(--acc)}
.gui-points b{color:var(--text);font-weight:600}
"""


def render(lang: str, html: str):
    """用生成器输出替换各标记块（CSS、工作原理区、GUI 区）；返回 (html, 各块文本)。"""
    html = patch(lang, html)
    out = {}
    for name in ("HOWSEC", "GUISEC"):
        s_, e_ = f"<!-- {name}:START -->", f"<!-- {name}:END -->"
        assert s_ in html and e_ in html, f"markers for {name} missing"
        i = html.index(s_)
        j = html.index(e_, i) + len(e_)
        out[name] = html[i:j]
        html = html[:i] + f"@@{name}@@" + html[j:]      # 先占位，保证另一个同名标记不被误匹配
    t = T[lang]
    new = {
        "HOWSEC": block("HOWSEC", "HOWSEC",
                        '<section id="how" class="reveal">\n  <div class="wrap">\n    <h2>%s</h2>\n    <p class="lead">%s</p>\n    %s\n  </div>\n</section>'
                        % (esc(t["how_title"]), t["how_lead"], flow_block(t))),
        "GUISEC": block("GUISEC", "GUISEC",
                        '<section id="gui" class="reveal">\n  <div class="wrap">\n    <h2>%s</h2>\n    <p class="lead">%s</p>\n'
                        '    <div class="gui-grid">\n      <div>\n        <ul class="gui-points">\n          <li>%s</li>\n          <li>%s</li>\n          <li>%s</li>\n        </ul>\n      </div>\n'
                        '      <div class="gui-wrap">\n%s\n      </div>\n    </div>\n  </div>\n</section>'
                        % (esc(t["gui_title"]), t["gui_lead"], t["gui_li1"], t["gui_li2"], t["gui_li3"], gui_mock(t))),
    }
    for name, blk in new.items():
        html = html.replace(f"@@{name}@@", blk, 1)
    return html, new


def main() -> int:
    check = "--check" in sys.argv
    rc = 0
    for lang, path in PAGES.items():
        html = path.read_text(encoding="utf-8")
        new, _ = render(lang, html)
        if new != html:
            if check:
                print(f"OUT OF SYNC: {path.relative_to(ROOT)} (run: python3 scripts/site-svg.py)")
                rc = 1
            else:
                path.write_text(new, encoding="utf-8")
                print(f"updated {path.relative_to(ROOT)}")
        else:
            print(f"in sync: {path.relative_to(ROOT)}")
    return rc


if __name__ == "__main__":
    sys.exit(main())
