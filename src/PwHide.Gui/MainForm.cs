using PwHide.Core;

namespace PwHide.Gui;

/// <summary>主界面：条目列表（列出）+ 新建/编辑/删除 + 占位符查看。
/// 写事务在 Vault.FileLock 持锁下用新开的 Vault 实例完成（避免常驻陈旧快照覆盖 CLI 的并发写入，
/// 与 CLI"先取锁再读再写"的互斥语义一致）；读取仅元数据，不需要口令。</summary>
internal sealed class MainForm : Form
{
    private readonly string _home;
    private readonly string _passphrase;   // GUI 会话内存活（威胁模型声明的 GUI 暴露面）
    private readonly ListView _list = new() { View = View.Details, FullRowSelect = true, MultiSelect = false, Dock = DockStyle.Fill };
    private readonly ToolStrip _toolbar = new();
    private readonly StatusStrip _status = new();
    private readonly ToolStripStatusLabel _statusText = new();
    private readonly ToolStripButton _edit = new();
    private readonly ToolStripButton _delete = new();

    public MainForm(string home, string passphrase)
    {
        _home = home;
        _passphrase = passphrase;
        Text = "pwhide";
        Width = 900;
        Height = 520;
        Font = new Font("Segoe UI", 10f);

        _list.Columns.Add(L("name", "名称"), 160);
        _list.Columns.Add(L("type", "类型"), 90);
        _list.Columns.Add(L("user", "账号"), 130);
        _list.Columns.Add(L("tenant", "租户"), 90);
        _list.Columns.Add(L("fields (plain/encrypted)", "字段（明文/加密）"), 320);
        _list.SelectedIndexChanged += (_, _) => SyncSelection();
        _list.ItemActivate += (_, _) => EditSelected();   // 双击 = 编辑

        _toolbar.Items.Add(L("New entry…", "新建条目…"), null, (_, _) => CreateEntry());
        _edit.Text = L("Edit…", "编辑…");
        _edit.Click += (_, _) => EditSelected();
        _toolbar.Items.Add(_edit);
        _delete.Text = L("Delete", "删除");
        _delete.Click += (_, _) => DeleteSelected();
        _toolbar.Items.Add(_delete);
        _toolbar.Items.Add(L("Placeholders", "占位符"), null, (_, _) => ShowPlaceholders());
        _toolbar.Items.Add(L("Refresh", "刷新"), null, (_, _) => Reload());
        _toolbar.Items.Add(new ToolStripSeparator());
        var langItem = new ToolStripButton(L("中文", "English"));
        langItem.Click += (_, _) =>
        {
            Loc.Save(_home, Loc.Lang == "zh" ? "en" : "zh");
            MessageBox.Show(L("Language changed. Reopen the window to apply.",
                              "语言已切换。重新打开窗口后生效。"), "pwhide");
        };
        _toolbar.Items.Add(langItem);

        _status.Items.Add(_statusText);

        Controls.Add(_list);
        Controls.Add(_toolbar);
        Controls.Add(_status);

        Reload();
    }

    private static string L(string en, string zh) => Loc.T(en, zh);

    private void SyncSelection()
    {
        var has = _list.SelectedItems.Count > 0;
        _edit.Enabled = has;
        _delete.Enabled = has;
    }

    /// <summary>刷新列表：重新从磁盘读（列表只需元数据，无需解锁；同时能看到 CLI 的最新写入）。</summary>
    private void Reload(string? selectName = null)
    {
        var selected = selectName ?? (_list.SelectedItems.Count > 0 ? _list.SelectedItems[0].Text : null);
        _list.Items.Clear();
        using var fresh = Vault.Open(_home);
        foreach (var e in fresh.Data.Entries)
        {
            var plain = string.Join(", ", e.PlainFields.Select(kv => $"{kv.Key}={kv.Value}"));
            var enc = string.Join(", ", e.Fields.Select(f => f.Name));
            var fields = plain.Length > 0 && enc.Length > 0 ? plain + " / " + enc : plain + enc;
            var item = new ListViewItem(e.Name)
            {
                SubItems = { e.Type ?? "-", e.Username ?? "-", e.Tenant ?? "-", fields },
            };
            _list.Items.Add(item);
            if (selected == e.Name) item.Selected = true;   // 编辑/刷新后保持选中行
        }
        SyncSelection();
        _statusText.Text = L($"{_home}  ·  {fresh.Data.Entries.Count} entries  ·  double-click an entry to edit",
                             $"{_home}  ·  {fresh.Data.Entries.Count} 个条目  ·  双击条目可编辑");
    }

    /// <summary>条目状态指纹：检测"编辑期间被 CLI/另一窗口改动"（UpdatedAt 秒级粒度，故并入每次写入都会变的 Nonce）。</summary>
    private static string Fingerprint(VaultEntry e) => string.Join("\u0001",
        e.UpdatedAt, e.Type ?? "", e.Username ?? "", e.Tenant ?? "", e.Nonce, e.Ct,
        string.Join(",", e.Fields.Select(f => f.Name + ":" + f.Nonce)),
        string.Join(",", e.PlainFields.OrderBy(kv => kv.Key, StringComparer.Ordinal).Select(kv => kv.Key + "=" + kv.Value)));

    private void CreateEntry()
    {
        using var fresh = Vault.Open(_home);   // 仅元数据：新建表单只用于重名预检
        using var form = EntryForm.Create(fresh.Data.Entries.Select(e => e.Name));
        if (form.ShowDialog() != DialogResult.OK) return;
        try
        {
            string? exists = null;
            {
                // 写事务：持锁 + 新开实例（读到锁后最新状态），失败只丢弃该实例、不影响后续
                using var _lock = Vault.FileLock.Acquire(_home);
                using var vault = Vault.Open(_home);
                vault.Unlock(_passphrase);
                // 新建不得静默合并到同名条目（GetOrAdd 是 upsert，会覆盖其密码）：表单打开后被 CLI 建好的
                // 同名条目也在此拦截。要改既有条目请走"编辑…"
                if (vault.Find(form.EntryName) is not null)
                    exists = L($"An entry named \"{form.EntryName}\" already exists (it was created while the form was open). Nothing was saved - use Edit… to change it.",
                               $"已存在同名条目 {form.EntryName}（表单打开期间被创建）。本次未保存——请用\"编辑…\"修改它。");
                else
                {
                    var entry = vault.GetOrAdd(form.EntryName, form.Type, form.Username, form.Tenant);
                    vault.SetPassword(entry, form.NewPassword!);
                    foreach (var f in form.Fields)
                    {
                        if (f.Plain) vault.SetPlainField(entry, f.Name, f.Value);
                        else vault.SetField(entry, f.Name, f.Value);
                    }
                    vault.Save();
                }
            }
            if (exists is not null)
            {
                MessageBox.Show(exists, "pwhide", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }
            // 锁已释放（弹窗期间不持锁，避免模态框阻塞并发 CLI 写）
            Reload(form.EntryName);
            WarnWeakFields(form.Fields);
        }
        catch (Exception ex)
        {
            MessageBox.Show(Loc.Tr(ex.Message.Split('\n')[0]), "pwhide", MessageBoxButtons.OK, MessageBoxIcon.Error);
        }
    }

    /// <summary>
    /// 编辑条目：非加密信息（名称/类型/账号/租户/明文字段）带现值可改；密码与加密字段只能覆盖
    /// （表单从不载入密文值）。表单快照取自锁外读取，保存前先做陈旧检测，避免覆盖并发 CLI 写入。
    /// </summary>
    private void EditSelected()
    {
        if (_list.SelectedItems.Count == 0) return;
        var oldName = _list.SelectedItems[0].Text;
        using var fresh = Vault.Open(_home);   // 仅元数据：构造表单不需要口令，也不触碰密文
        var current = fresh.Find(oldName);
        if (current is null) { Reload(); return; }   // 已被并发删除
        var snapshot = Fingerprint(current);
        using var form = EntryForm.Edit(current, fresh.Data.Entries.Select(e => e.Name));
        if (form.ShowDialog() != DialogResult.OK) return;
        try
        {
            // 陈旧检测：锁内只读取指纹，随即放锁（弹窗期间不持锁，避免阻塞并发 CLI 写）
            string? latest;
            using (var probeLock = Vault.FileLock.Acquire(_home))
            {
                using var probe = Vault.Open(_home);
                latest = probe.Find(oldName) is { } p ? Fingerprint(p) : null;
            }
            if (latest is null)
            {
                // 打开表单后条目被删除：不复活、不保存
                MessageBox.Show(L("This entry no longer exists (it was deleted while you were editing). Nothing was saved.",
                                  "该条目已不存在（编辑期间被删除）。本次未保存任何内容。"),
                    "pwhide", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }
            if (latest != snapshot)
            {
                var overwrite = MessageBox.Show(
                    L("This entry was changed by another process (CLI or another window) while you were editing.\n\nSave anyway and overwrite those changes?",
                      "你编辑期间该条目被其他进程（CLI 或另一窗口）改动过。\n\n仍要保存并覆盖那些改动吗？"),
                    "pwhide", MessageBoxButtons.YesNo, MessageBoxIcon.Warning, MessageBoxDefaultButton.Button2);
                if (overwrite != DialogResult.Yes) return;
            }

            // 锁内只做复核与保存；任何提示都记下来、放锁之后再弹（弹窗期间不持锁，避免阻塞并发 CLI 写）
            string? failure = null;
            {
                using var _lock = Vault.FileLock.Acquire(_home);
                using var vault = Vault.Open(_home);
                vault.Unlock(_passphrase);
                var live = vault.Find(oldName);
                if (live is null)
                    failure = L("This entry was deleted while saving. Nothing was saved.",
                                "保存期间该条目被删除。本次未保存任何内容。");
                else if (Fingerprint(live) != latest)
                    // 确认之后又变了：不盲目覆盖，放弃本次保存
                    failure = L("The entry changed again while saving. Nothing was saved - reopen it and retry.",
                                "保存期间该条目再次被改动。本次未保存任何内容——请重新打开后重试。");
                else
                {
                    vault.Update(oldName, form.Renamed ? form.EntryName : null, form.Type, form.Username, form.Tenant,
                                 form.NewPassword,
                                 form.Fields.Select(f => new Vault.FieldUpdate(f.Name, f.Value, f.Plain)).ToList());
                    vault.Save();
                }
            }
            if (failure is not null)
            {
                MessageBox.Show(failure, "pwhide", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }
            Reload(form.EntryName);
            WarnWeakFields(form.Fields);
        }
        catch (Exception ex)
        {
            MessageBox.Show(Loc.Tr(ex.Message.Split('\n')[0]), "pwhide", MessageBoxButtons.OK, MessageBoxIcon.Error);
        }
    }

    /// <summary>加密字段值的弱值警告（与 CLI 同口径，非阻断）：事务完成、锁已释放后才弹。</summary>
    private void WarnWeakFields(IEnumerable<EntryForm.FieldRow> fields)
    {
        foreach (var f in fields)
            if (!f.Plain && f.Value.Length > 0 && WeakSecret.Check(f.Value) is { } reason)
                MessageBox.Show(
                    Loc.T($"Warning: encrypted field {f.Name}: {Loc.Tr(reason)} (may collide with normal output when injected)",
                          $"警告：加密字段 {f.Name}：{reason}（作为密文注入时可能与正常输出碰撞）"),
                    "pwhide", MessageBoxButtons.OK, MessageBoxIcon.Warning);
    }

    private void DeleteSelected()
    {
        if (_list.SelectedItems.Count == 0) return;
        var name = _list.SelectedItems[0].Text;
        // 破坏性确认：默认按钮在 No（回车不会误删）。CLI delete 无确认直接执行；GUI 主动加确认是更安全的加强
        if (MessageBox.Show(
                L($"Delete entry \"{name}\"?", $"删除条目 {name}？"),
                "pwhide", MessageBoxButtons.YesNo, MessageBoxIcon.Question,
                MessageBoxDefaultButton.Button2) != DialogResult.Yes) return;
        try
        {
            using var _lock = Vault.FileLock.Acquire(_home);
            using var vault = Vault.Open(_home);
            vault.Unlock(_passphrase);
            vault.Delete(name);
            vault.Save();
            Reload();
        }
        catch (Exception ex)
        {
            MessageBox.Show(Loc.Tr(ex.Message.Split('\n')[0]), "pwhide", MessageBoxButtons.OK, MessageBoxIcon.Error);
        }
    }

    private void ShowPlaceholders()
    {
        if (_list.SelectedItems.Count == 0) return;
        using var fresh = Vault.Open(_home);
        var e = fresh.Find(_list.SelectedItems[0].Text);
        if (e is null) return;
        var lines = new List<string>();
        if (e.Ct.Length > 0) lines.Add(Vault.Token(e.Name, null));
        if (e.Username is not null) lines.Add(Vault.Token(e.Name, "user"));
        if (e.Tenant is not null) lines.Add(Vault.Token(e.Name, "tenant"));
        foreach (var f in e.Fields) lines.Add(Vault.Token(e.Name, f.Name));
        foreach (var kv in e.PlainFields) lines.Add(Vault.Token(e.Name, kv.Key));
        MessageBox.Show(string.Join("\n", lines), L("Available placeholders", "可用占位符"));
    }

    /// <summary>窗体销毁时释放资源（WinForms 关闭走 Dispose(bool)，非接口映射）。</summary>
    protected override void Dispose(bool disposing)
    {
        base.Dispose(disposing);
    }
}
