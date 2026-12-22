using PwHide.Core;

namespace PwHide.Gui;

/// <summary>
/// 条目表单：新建与编辑共用一套校验与字段网格。
/// 编辑模式的安全边界（与 CLI 的 I1 同口径）：密码与加密字段的现值绝不载入表单——只能覆盖
/// （密码留空 = 保持不变；加密字段留空 = 保持原密文）。类型/账号/租户、条目名（重命名）、
/// 明文字段属于非加密信息，带现值直接修改。
/// 密码 Trim、二次确认比对、弱密码警告（默认 No）、字段去重与空值校验——全部对齐 CLI 的 set 行为。
/// </summary>
internal sealed class EntryForm : Form
{
    /// <summary>编辑结果中的一个字段。Existing=条目里已有该字段；加密的既有字段 Value 为空 = 保持原密文。</summary>
    public readonly record struct FieldRow(string Name, string Value, bool Plain, bool Existing);

    /// <summary>网格行来源标记：既有字段（字段名与加密属性锁定）。新行无标记。</summary>
    private readonly record struct RowTag(bool Plain);

    private readonly VaultEntry? _existing;          // 被编辑条目：只读元数据与明文字段，不触碰密文
    private readonly HashSet<string> _otherNames;    // 重命名查重（不含自身）

    private readonly TextBox _name = new();
    private readonly TextBox _type = new();
    private readonly TextBox _user = new();
    private readonly TextBox _tenant = new();
    private readonly TextBox _pass = new() { UseSystemPasswordChar = true };
    private readonly TextBox _pass2 = new() { UseSystemPasswordChar = true };
    private readonly CheckBox _forceWeak = new() { AutoSize = true };
    private readonly DataGridView _grid = new();
    private readonly Button _remove = new();
    private readonly Button _ok = new() { DialogResult = DialogResult.OK };
    private readonly Button _cancel = new() { DialogResult = DialogResult.Cancel };
    private readonly Font _hintFont;

    private bool IsEdit => _existing is not null;

    public string EntryName => _name.Text.Trim();
    public bool Renamed => IsEdit && EntryName != _existing!.Name;
    public string? Type => NullIfEmpty(_type.Text.Trim());
    public string? Username => NullIfEmpty(_user.Text.Trim());
    public string? Tenant => NullIfEmpty(_tenant.Text.Trim());
    /// <summary>新密码（已 Trim）。编辑模式留空 → null：保持原密码密文不动。</summary>
    public string? NewPassword { get; private set; }
    public readonly List<FieldRow> Fields = [];
    /// <summary>编辑模式：被移除的现有字段（网格里已不存在的既有字段）。</summary>
    public readonly List<string> RemovedPlain = [];
    public readonly List<string> RemovedEncrypted = [];

    // 测试钩子（CI 无交互桌面）：替换模态弹窗；生产环境恒为 null → 走 MessageBox
    internal static Func<string, bool>? HookConfirm { get; set; }    // 确认框：返回是否继续
    internal static Action<string>? HookProblems { get; set; }       // 校验问题列表
    // 测试访问器（GUI 逻辑测试直接读写控件，无需消息循环）
    internal DataGridView Grid => _grid;
    internal TextBox NameBox => _name;
    internal TextBox TypeBox => _type;
    internal TextBox UserBox => _user;
    internal TextBox TenantBox => _tenant;
    internal TextBox PassBox => _pass;
    internal TextBox PassBox2 => _pass2;
    internal CheckBox ForceWeak => _forceWeak;

    /// <param name="existingNames">当前库内全部条目名（新建重名预检：新建不得静默合并到同名条目）。</param>
    public static EntryForm Create(IEnumerable<string> existingNames) => new(null, existingNames);
    /// <param name="allNames">当前库内全部条目名（重命名查重）。</param>
    public static EntryForm Edit(VaultEntry entry, IEnumerable<string> allNames) =>
        new(entry, allNames.Where(n => n != entry.Name));

    private EntryForm(VaultEntry? existing, IEnumerable<string> otherNames)
    {
        _existing = existing;
        _otherNames = new HashSet<string>(otherNames, StringComparer.Ordinal);

        Text = IsEdit ? Loc.T("pwhide - edit entry", "pwhide - 编辑条目") : Loc.T("pwhide - new entry", "pwhide - 新建条目");
        FormBorderStyle = FormBorderStyle.FixedDialog;
        MaximizeBox = false;
        MinimizeBox = false;
        StartPosition = FormStartPosition.CenterScreen;
        Font = new Font("Segoe UI", 10f);
        Width = 600;
        Height = 560;

        _ok.Text = Loc.T("Save", "保存");
        _cancel.Text = Loc.T("Cancel", "取消");
        _forceWeak.Text = Loc.T("allow weak password (--force-weak)", "允许弱密码（--force-weak）");
        _hintFont = new Font(Font, FontStyle.Italic);

        var table = new TableLayoutPanel { Dock = DockStyle.Top, Height = 200, ColumnCount = 2, Padding = new Padding(12) };
        table.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 150));
        table.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        AddRow(table, L("name", "名称"), _name);
        AddRow(table, L("type", "类型"), _type);
        AddRow(table, L("user", "账号"), _user);
        AddRow(table, L("tenant", "租户"), _tenant);
        AddRow(table, IsEdit
            ? L("new password (blank = keep)", "新密码（留空 = 保持不变）")
            : L("password", "密码"), _pass);
        AddRow(table, L("confirm", "再次确认"), _pass2);
        table.Controls.Add(_forceWeak, 1, table.RowCount);

        var hint = new Label { Dock = DockStyle.Top, Height = 30, Padding = new Padding(12, 6, 0, 0), ForeColor = Color.DimGray };
        hint.Text = IsEdit
            ? L("Renaming changes every placeholder of this entry - update the commands and scripts that use it.",
                "改名会改变该条目的全部占位符——请同步更新使用它们的命令与脚本。")
            : L("Encrypted by default. Weak passwords are rejected unless explicitly allowed.",
                "默认加密存储。弱密码默认拒绝，需显式允许。");

        _grid.Dock = DockStyle.Fill;
        _grid.AllowUserToAddRows = true;
        _grid.AllowUserToDeleteRows = true;
        _grid.RowHeadersVisible = false;
        _grid.MultiSelect = false;
        _grid.AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.Fill;
        _grid.Columns.Add("f", L("field", "字段名"));
        _grid.Columns.Add("v", L("value", "值"));
        _grid.Columns.Add(new DataGridViewCheckBoxColumn
        {
            Name = "enc",
            HeaderText = Loc.T("encrypted", "加密"),
            FillWeight = 60,
        });
        // 新行的加密复选框默认为 true（与视觉一致：新行勾选=加密；取消勾选才存明文）
        _grid.DefaultValuesNeeded += (_, e) => e.Row.Cells["enc"].Value = true;
        // 既有加密字段：值为空 = 保持原密文。单元格值始终为 ""（编辑控件里不会出现占位文案），
        // 灰色斜体提示只画在单元格上
        _grid.CellPainting += Grid_CellPainting;
        _grid.SelectionChanged += (_, _) => _remove.Enabled = _grid.CurrentRow is { IsNewRow: false };
        _grid.ShowCellToolTips = true;
        _grid.CellToolTipTextNeeded += (_, e) =>
        {
            if (IsEncryptedExisting(e.RowIndex))
                e.ToolTipText = L("Encrypted: the stored value is never shown. Type a new value to replace it; leave it blank to keep it.",
                                  "已加密：现值永不显示。输入新值即覆盖；留空保持不变。");
            else if (e.RowIndex >= 0 && _grid.Rows[e.RowIndex].Tag is not null && e.ColumnIndex != 1)
                e.ToolTipText = L("Existing field: the name and the encrypted/plain choice are fixed (remove and re-add to change them)",
                                  "既有字段：字段名与加密/明文属性不可改（需改变请删除后重新添加）");
        };

        _remove.Text = L("Remove field", "删除字段");
        _remove.Enabled = false;
        _remove.AutoSize = true;
        _remove.Click += (_, _) => RemoveCurrentRow();

        var fieldLabel = new Label
        {
            Text = IsEdit
                ? L("Fields: plain values are editable; encrypted values are never shown - type to replace, leave blank to keep",
                    "字段：明文字段可直接修改；加密字段不显示现值——输入新值即覆盖，留空保持不变")
                : L("Custom fields (uncheck \"encrypted\" for plain fields like IP/protocol)",
                    "自定义字段（\"加密\"取消勾选即存明文，如 IP/协议）"),
            Dock = DockStyle.Top,
            Height = 30,
            Padding = new Padding(12, 8, 0, 0),
        };

        var fieldPanel = new Panel { Dock = DockStyle.Fill, Padding = new Padding(12, 4, 12, 12) };
        fieldPanel.Controls.Add(_grid);
        fieldPanel.Controls.Add(fieldLabel);

        var bottom = new FlowLayoutPanel { Dock = DockStyle.Bottom, Height = 48, FlowDirection = FlowDirection.RightToLeft, Padding = new Padding(12) };
        bottom.Controls.Add(_ok);
        bottom.Controls.Add(_cancel);
        bottom.Controls.Add(_remove);

        Controls.Add(fieldPanel);
        Controls.Add(hint);       // 后添加者先停靠：bottom → table（顶）→ hint（紧贴表格下方）→ 填充区
        Controls.Add(table);
        Controls.Add(bottom);
        AcceptButton = _ok;
        CancelButton = _cancel;

        if (_existing is not null)
        {
            _name.Text = _existing.Name;
            _type.Text = _existing.Type ?? "";
            _user.Text = _existing.Username ?? "";
            _tenant.Text = _existing.Tenant ?? "";
            foreach (var f in _existing.Fields) AddExistingRow(f.Name, "", plain: false);
            foreach (var kv in _existing.PlainFields) AddExistingRow(kv.Key, kv.Value, plain: true);
        }
    }

    private void AddExistingRow(string name, string value, bool plain)
    {
        var row = _grid.Rows[_grid.Rows.Add(name, value, !plain)];
        row.Tag = new RowTag(plain);
        row.Cells[0].ReadOnly = true;               // 既有字段不可改名（改名需在新名下重加密）
        row.Cells["enc"].ReadOnly = true;           // 加密/明文属性不可切换（改为明文=降级为 AI 可见）
        row.Cells[0].Style.BackColor = Color.FromArgb(0xF2, 0xF2, 0xF2);
        row.Cells["enc"].Style.BackColor = Color.FromArgb(0xF2, 0xF2, 0xF2);
    }

    private bool IsEncryptedExisting(int rowIndex) =>
        rowIndex >= 0 && rowIndex < _grid.Rows.Count
        && _grid.Rows[rowIndex].Tag is RowTag { Plain: false }
        && (_grid.Rows[rowIndex].Cells[1].Value is null || Convert.ToString(_grid.Rows[rowIndex].Cells[1].Value) is "");

    private void Grid_CellPainting(object? sender, DataGridViewCellPaintingEventArgs e)
    {
        if (e.ColumnIndex != 1 || e.Value is not null && Convert.ToString(e.Value) is not "" || !IsEncryptedExisting(e.RowIndex))
            return;
        e.Paint(e.CellBounds, DataGridViewPaintParts.All & ~DataGridViewPaintParts.ContentForeground);
        var bounds = e.CellBounds;
        bounds.Inflate(-4, -1);
        TextRenderer.DrawText(e.Graphics!,
            L("••••••  (encrypted - type to replace)", "••••••  （已加密——输入新值即覆盖）"),
            _hintFont, bounds, Color.Gray,
            TextFormatFlags.VerticalCenter | TextFormatFlags.Left | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
        e.Handled = true;
    }

    /// <summary>删除当前行。移除既有加密字段不可恢复（现值从未显示过），需确认（默认 No）。</summary>
    internal void RemoveCurrentRow()
    {
        if (_grid.CurrentRow is not { IsNewRow: false } row) return;
        var name = Convert.ToString(row.Cells[0].Value) ?? "";
        if (row.Tag is RowTag { Plain: false } && !Confirm(
                Loc.T($"Remove encrypted field {name}?\n\nIts stored value cannot be recovered.",
                      $"删除加密字段 {name}？\n\n已存的值无法恢复。"), defaultYes: false))
            return;
        _grid.Rows.Remove(row);
    }

    /// <summary>确认框（默认按钮 = defaultYes ? Yes : No）。</summary>
    private static bool Confirm(string text, bool defaultYes) =>
        HookConfirm is not null ? HookConfirm(text)
            : MessageBox.Show(text, "pwhide", MessageBoxButtons.YesNo, MessageBoxIcon.Warning,
                              defaultYes ? MessageBoxDefaultButton.Button1 : MessageBoxDefaultButton.Button2) == DialogResult.Yes;

    private static void ShowProblems(List<string> problems)
    {
        if (HookProblems is not null) HookProblems(string.Join("\n", problems));
        else MessageBox.Show(string.Join("\n", problems), "pwhide", MessageBoxButtons.OK, MessageBoxIcon.Warning);
    }

    /// <summary>与 Vault.ValidateName 同规则的前端预检（最终仍由 Core 强制），让用户在表单内即时看到问题。</summary>
    private static bool IsValidName(string s)
    {
        if (s.Length is 0 or > 64) return false;
        if (!char.IsAsciiLetterOrDigit(s[0]) && s[0] != '_') return false;
        foreach (var c in s)
            if (!char.IsAsciiLetterOrDigit(c) && c is not ('_' or '-')) return false;
        return true;
    }

    private static string L(string en, string zh) => Loc.T(en, zh);

    private static string? NullIfEmpty(string s) => s.Length == 0 ? null : s;

    private static void AddRow(TableLayoutPanel table, string label, Control control)
    {
        table.Controls.Add(new Label { Text = label, AutoSize = true, Margin = new Padding(3, 8, 3, 3) }, 0, table.RowCount);
        table.Controls.Add(control, 1, table.RowCount);
        table.RowCount++;
    }

    /// <summary>
    /// OK 校验 + 确认：名称/重名、密码（编辑模式留空=不改）、字段收集/去重/空值、弱密码与改名确认。
    /// 返回 false 表示不能保存（调用方须取消关闭并把 DialogResult 重置为 None）；problems 为校验问题（空=仅是用户在确认框选择了否）。
    /// 通过后结果在 EntryName/Renamed/NewPassword/Fields/Removed* 中。
    /// </summary>
    internal bool TryValidate(out List<string> problems)
    {
        problems = [];
        var name = EntryName;
        var pw = _pass.Text.Trim();
        // 任一密码格有输入 = 要改密码（编辑模式两格全空 = 保持不变）
        var changePassword = _pass.Text.Length > 0 || _pass2.Text.Length > 0;

        if (name.Length == 0) problems.Add(L("name is required", "名称不能为空"));
        else if (!IsValidName(name))
            problems.Add(L("name: only letters/digits/underscore/hyphen, starting with a letter or digit, length 1-64 (no '.')",
                           "名称仅允许字母/数字/下划线/连字符，以字母或数字开头，长度 1-64（不能含 '.'）"));
        else if (_otherNames.Contains(name))   // 新建：不得静默合并到同名条目；编辑：仅改名后才会命中（自身已排除）
            problems.Add(IsEdit
                ? L($"an entry named {name} already exists", $"已存在同名条目 {name}")
                : L($"an entry named {name} already exists (use Edit… to change it)", $"已存在同名条目 {name}（修改请用\"编辑…\"）"));

        if (changePassword)
        {
            if (pw.Length == 0)
                problems.Add(L("password cannot be empty (or only whitespace)", "密码不能为空（或全是空白）"));
            else if (pw != _pass2.Text.Trim())
                problems.Add(L("passwords do not match", "两次输入不一致"));
        }
        else if (!IsEdit)
            problems.Add(L("password cannot be empty (or only whitespace)", "密码不能为空（或全是空白）"));

        Fields.Clear();
        RemovedPlain.Clear();
        RemovedEncrypted.Clear();
        var kept = new HashSet<string>(StringComparer.Ordinal);
        foreach (DataGridViewRow row in _grid.Rows)
        {
            if (row.IsNewRow) break;
            var existing = row.Tag is RowTag tag ? tag : (RowTag?)null;
            var fname = Convert.ToString(row.Cells[0].Value)?.Trim() ?? "";
            var fval = Convert.ToString(row.Cells[1].Value)?.Trim() ?? "";
            var enc = row.Cells["enc"].Value is null ? true : Convert.ToBoolean(row.Cells["enc"].Value);
            if (fname.Length == 0 && fval.Length == 0 && existing is null) continue;
            if (fname.Length == 0) { problems.Add(L("a field has no name", "有一个字段没有填写字段名")); continue; }
            if (existing is null && (!IsValidName(fname) || fname is "user" or "tenant"))
                problems.Add(L($"field {fname}: invalid name (letters/digits/_/- only, 1-64, no '.'; 'user'/'tenant' reserved)",
                               $"字段 {fname} 名字非法（仅字母/数字/_/-，1-64，不能含 '.'；user/tenant 为保留字）"));
            var plain = existing?.Plain ?? !enc;
            // 既有加密字段：空值 = 保持原密文；其余字段值必填
            if (fval.Length == 0 && existing is not { Plain: false })
            {
                problems.Add(L($"field {fname} has an empty value", $"字段 {fname} 的值为空"));
                continue;
            }
            if (!kept.Add(fname)) { problems.Add(L($"duplicate field: {fname}", $"字段重复：{fname}")); continue; }
            Fields.Add(new FieldRow(fname, fval, plain, existing is not null));
        }
        if (_existing is not null)
        {
            RemovedEncrypted.AddRange(_existing.Fields.Select(f => f.Name).Where(n => !kept.Contains(n)));
            RemovedPlain.AddRange(_existing.PlainFields.Keys.Where(n => !kept.Contains(n)));
        }

        if (problems.Count > 0) return false;

        // 弱密码警告（与 CLI 同口径）：默认按钮 No（回车不会误存弱密码）
        if (changePassword && !_forceWeak.Checked && WeakSecret.Check(pw) is { } reason
            && !Confirm(Loc.T($"Weak password: {Loc.Tr(reason)}\n\nSave anyway?", $"弱密码：{reason}\n\n仍要保存吗？"), defaultYes: false))
            return false;

        // 改名确认：占位符全部改变，旧命令会以退出码 4 失败（默认 Yes：改名本身是用户的明确操作）
        if (Renamed
            && !Confirm(Loc.T($"Rename \"{_existing!.Name}\" to \"{name}\"?\n\nEvery placeholder changes ({{{_existing.Name}}} -> {{{name}}}). Update the commands and scripts that use them.",
                              $"将 {_existing.Name} 改名为 {name}？\n\n全部占位符随之改变（{{{_existing.Name}}} -> {{{name}}}）。请同步更新使用它们的命令与脚本。"),
                       defaultYes: true))
            return false;

        NewPassword = changePassword ? pw : null;
        return true;
    }

    protected override void OnFormClosing(FormClosingEventArgs e)
    {
        if (DialogResult == DialogResult.OK && !TryValidate(out var problems))
        {
            e.Cancel = true;
            DialogResult = DialogResult.None;   // 防止之后点 X 关闭时按 OK 重走校验/弱密码确认
            if (problems.Count > 0) ShowProblems(problems);
        }
        base.OnFormClosing(e);
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing) _hintFont.Dispose();
        base.Dispose(disposing);
    }
}
