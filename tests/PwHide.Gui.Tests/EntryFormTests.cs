using System.Windows.Forms;
using PwHide.Core;
using PwHide.Gui;
using Xunit;

namespace PwHide.Gui.Tests;

/// <summary>
/// WinForms 条目表单的逻辑测试（仅 Windows 运行，其余平台自跳过；不需要消息循环或交互桌面：
/// 直接构造控件并调用 TryValidate）。契约与 CLI 的 set / Vault.Update 同口径：
/// 编辑模式从不载入密码与加密字段的现值（只能覆盖）；非加密信息带现值可改；
/// 名称/密码/字段校验、弱密码与改名确认、删除加密字段确认。
/// </summary>
[Collection("gui-forms")]
public class EntryFormTests : IDisposable
{
    private const string Strong = "Xk9#mQ2$vL7p";
    private const string Weak = "password123";

    public EntryFormTests()
    {
        Loc.SetLang("en");
        ResetHooks();
    }

    public void Dispose()
    {
        Loc.SetLang("en");        // 进程级状态：退出恢复，勿污染其他用例
        ResetHooks();
    }

    private static void ResetHooks()
    {
        EntryForm.HookConfirm = null;
        EntryForm.HookProblems = null;
    }

    private static VaultEntry Sample() => new()
    {
        Name = "db", Type = "database", Username = "root", Tenant = "prod", Nonce = "n", Ct = "c",
        Fields = [new() { Name = "api_key", Nonce = "n1", Ct = "c1" }, new() { Name = "token", Nonce = "n2", Ct = "c2" }],
        PlainFields = { ["host"] = "127.0.0.1" },
    };

    /// <summary>在 STA 线程上运行（WinForms 要求）；异常回到测试线程。非 Windows 直接跳过。</summary>
    private static void OnWindows(Action body)
    {
        if (!OperatingSystem.IsWindows()) return;
        Exception? err = null;
        var t = new Thread(() => { try { body(); } catch (Exception e) { err = e; } });
        t.SetApartmentState(ApartmentState.STA);
        t.Start();
        t.Join();
        if (err is not null) throw err;
    }

    private static DataGridViewRow Row(EntryForm f, string field) =>
        f.Grid.Rows.Cast<DataGridViewRow>().Single(r => !r.IsNewRow && Convert.ToString(r.Cells[0].Value) == field);

    // ---------- 新建 ----------

    [Fact]
    public void Create_RequiresNameAndPassword()
    {
        OnWindows(() =>
        {
            using var f = EntryForm.Create([]);
            var ok = f.TryValidate(out var problems);
            Assert.False(ok);
            Assert.Contains(problems, p => p.Contains("name is required"));
            Assert.Contains(problems, p => p.Contains("password cannot be empty"));
            Assert.Null(f.NewPassword);
        });
    }

    [Fact]
    public void Create_CollectsFields_PlainWhenUnchecked_WhitespaceTrimmed()
    {
        OnWindows(() =>
        {
            using var f = EntryForm.Create([]);
            f.NameBox.Text = "db";
            f.PassBox.Text = f.PassBox2.Text = "  " + Strong + "  ";
            f.Grid.Rows.Add("host", " 127.0.0.1 ", true);    // 勾选加密
            f.Grid.Rows.Add("port", "5432", false);          // 取消勾选 = 明文
            f.Grid.Rows.Add(new object[] { "", "" });          // 未触碰的行：忽略（加密格未赋值）
            var ok = f.TryValidate(out var problems);
            Assert.True(ok, string.Join(" | ", problems));
            Assert.Equal(Strong, f.NewPassword);
            Assert.Equal(2, f.Fields.Count);
            Assert.Equal(new EntryForm.FieldRow("host", "127.0.0.1", Plain: false, Existing: false), f.Fields[0]);
            Assert.Equal(new EntryForm.FieldRow("port", "5432", Plain: true, Existing: false), f.Fields[1]);
        });
    }

    [Fact]
    public void Create_ExistingName_Rejected()
    {
        OnWindows(() =>
        {
            // 新建撞到同名条目：拒绝（GetOrAdd 是 upsert，会静默覆盖既有条目的密码）
            using var f = EntryForm.Create(["db", "ssh-box"]);
            f.NameBox.Text = "db";
            f.PassBox.Text = f.PassBox2.Text = Strong;
            Assert.False(f.TryValidate(out var problems));
            Assert.Contains(problems, p => p.Contains("already exists") && p.Contains("Edit"));
            Assert.Null(f.NewPassword);

            using var f2 = EntryForm.Create(["db"]);
            f2.NameBox.Text = "db3";
            f2.PassBox.Text = f2.PassBox2.Text = Strong;
            Assert.True(f2.TryValidate(out _));
        });
    }

    [Fact]
    public void Create_WeakPassword_NeedsExplicitConfirmation()
    {
        OnWindows(() =>
        {
            using var f = EntryForm.Create([]);
            f.NameBox.Text = "db";
            f.PassBox.Text = f.PassBox2.Text = Weak;
            EntryForm.HookConfirm = _ => false;
            Assert.False(f.TryValidate(out var problems));
            Assert.Empty(problems);                     // 不是校验错误，只是用户在确认框选了否
            Assert.Null(f.NewPassword);

            EntryForm.HookConfirm = _ => true;
            Assert.True(f.TryValidate(out _));
            Assert.Equal(Weak, f.NewPassword);

            EntryForm.HookConfirm = _ => throw new InvalidOperationException("confirm must not be shown when --force-weak is checked");
            using var f2 = EntryForm.Create([]);
            f2.NameBox.Text = "db";
            f2.PassBox.Text = f2.PassBox2.Text = Weak;
            f2.ForceWeak.Checked = true;
            Assert.True(f2.TryValidate(out _));
        });
    }

    [Fact]
    public void Create_PasswordMismatch_AndInvalidFieldName_Reported()
    {
        OnWindows(() =>
        {
            using var f = EntryForm.Create([]);
            f.NameBox.Text = "db";
            f.PassBox.Text = Strong;
            f.PassBox2.Text = Strong + "x";
            f.Grid.Rows.Add("bad.name", "v", true);
            f.Grid.Rows.Add("user", "v", true);
            f.Grid.Rows.Add("a", "1", true);
            f.Grid.Rows.Add("a", "2", true);
            Assert.False(f.TryValidate(out var problems));
            Assert.Contains(problems, p => p.Contains("passwords do not match"));
            Assert.Contains(problems, p => p.Contains("bad.name") && p.Contains("invalid name"));
            Assert.Contains(problems, p => p.Contains("user") && p.Contains("invalid name"));
            Assert.Contains(problems, p => p.Contains("duplicate field: a"));
            Assert.Equal(4, problems.Count);                        // 四个问题一次全部报出
        });
    }

    // ---------- 编辑：现值边界 ----------

    [Fact]
    public void Edit_LoadsMetadataButNeverSecrets()
    {
        OnWindows(() =>
        {
            using var f = EntryForm.Edit(Sample(), ["db", "db2"]);
            Assert.Equal("db", f.NameBox.Text);
            Assert.Equal("database", f.TypeBox.Text);
            Assert.Equal("root", f.UserBox.Text);
            Assert.Equal("prod", f.TenantBox.Text);
            Assert.Equal("", f.PassBox.Text);
            Assert.Equal("", f.PassBox2.Text);
            var rows = f.Grid.Rows.Cast<DataGridViewRow>().Where(r => !r.IsNewRow).ToList();
            Assert.Equal(new[] { "api_key", "token", "host" }, rows.Select(r => Convert.ToString(r.Cells[0].Value)).ToArray());
            Assert.Equal("", Convert.ToString(Row(f, "api_key").Cells[1].Value));   // 加密字段：值格为空
            Assert.Equal("", Convert.ToString(Row(f, "token").Cells[1].Value));
            Assert.Equal("127.0.0.1", Convert.ToString(Row(f, "host").Cells[1].Value));   // 明文字段：带现值
            // 表单任何单元格都不含密文/Nonce（I1：编辑界面不触碰密文值）
            var everything = f.Grid.Rows.Cast<DataGridViewRow>()
                .SelectMany(r => r.Cells.Cast<DataGridViewCell>()).Select(c => Convert.ToString(c.Value) ?? "");
            Assert.DoesNotContain(everything, v => v is "c" or "n" or "c1" or "n1" or "c2" or "n2");
        });
    }

    [Fact]
    public void Edit_ExistingFieldCellsAreLocked()
    {
        OnWindows(() =>
        {
            using var f = EntryForm.Edit(Sample(), ["db"]);
            foreach (var name in new[] { "api_key", "token", "host" })
            {
                Assert.True(Row(f, name).Cells[0].ReadOnly);        // 不可改名（改名需在新名下重加密）
                Assert.True(Row(f, name).Cells["enc"].ReadOnly);    // 不可切换加密/明文
            }
            var newRow = f.Grid.Rows[f.Grid.Rows.Add("x", "y", true)];
            Assert.False(newRow.Cells[0].ReadOnly);
            Assert.False(newRow.Cells["enc"].ReadOnly);
        });
    }

    [Fact]
    public void Edit_NoChanges_KeepsEverything()
    {
        OnWindows(() =>
        {
            using var f = EntryForm.Edit(Sample(), ["db", "db2"]);
            Assert.True(f.TryValidate(out var problems), string.Join(" | ", problems));
            Assert.False(f.Renamed);
            Assert.Null(f.NewPassword);                              // 密码保持原密文
            Assert.Equal(new EntryForm.FieldRow("api_key", "", Plain: false, Existing: true), f.Fields[0]);
            Assert.Equal(new EntryForm.FieldRow("token", "", Plain: false, Existing: true), f.Fields[1]);
            Assert.Equal(new EntryForm.FieldRow("host", "127.0.0.1", Plain: true, Existing: true), f.Fields[2]);
            Assert.Empty(f.RemovedPlain);
            Assert.Empty(f.RemovedEncrypted);
        });
    }

    [Fact]
    public void Edit_OverwritesPasswordAndEncryptedField_BlankKeeps()
    {
        OnWindows(() =>
        {
            using var f = EntryForm.Edit(Sample(), ["db"]);
            Row(f, "api_key").Cells[1].Value = "  ak-NEW  ";
            Row(f, "token").Cells[1].Value = "   ";                   // 全空白 = 未改动 = 保持原密文
            f.PassBox.Text = f.PassBox2.Text = Strong;
            Assert.True(f.TryValidate(out var problems), string.Join(" | ", problems));
            Assert.Equal(Strong, f.NewPassword);
            Assert.Equal(new EntryForm.FieldRow("api_key", "ak-NEW", Plain: false, Existing: true), f.Fields[0]);
            Assert.Equal(new EntryForm.FieldRow("token", "", Plain: false, Existing: true), f.Fields[1]);
        });
    }

    [Fact]
    public void Edit_PlainFieldEditable_BlankRejected()
    {
        OnWindows(() =>
        {
            using var f = EntryForm.Edit(Sample(), ["db"]);
            Row(f, "host").Cells[1].Value = " db.internal ";
            Assert.True(f.TryValidate(out var problems), string.Join(" | ", problems));
            Assert.Equal(new EntryForm.FieldRow("host", "db.internal", Plain: true, Existing: true), f.Fields[2]);

            Row(f, "host").Cells[1].Value = "";
            Assert.False(f.TryValidate(out problems));
            Assert.Contains(problems, p => p.Contains("field host has an empty value"));
        });
    }

    [Fact]
    public void Edit_RemovedRowsAreTracked()
    {
        OnWindows(() =>
        {
            using var f = EntryForm.Edit(Sample(), ["db"]);
            f.Grid.Rows.Remove(Row(f, "token"));
            f.Grid.Rows.Remove(Row(f, "host"));
            Assert.True(f.TryValidate(out var problems), string.Join(" | ", problems));
            Assert.Equal(new[] { "token" }, f.RemovedEncrypted);
            Assert.Equal(new[] { "host" }, f.RemovedPlain);
            Assert.Equal(new[] { "api_key" }, f.Fields.Select(x => x.Name).ToArray());
        });
    }

    [Fact]
    public void Edit_NewRowsAdded_AndDuplicateOfExistingRejected()
    {
        OnWindows(() =>
        {
            using var f = EntryForm.Edit(Sample(), ["db"]);
            f.Grid.Rows.Add("port", "5432", false);
            f.Grid.Rows.Add("secret2", "s3cr3t-two", true);
            Assert.True(f.TryValidate(out var problems), string.Join(" | ", problems));
            Assert.Equal(new EntryForm.FieldRow("port", "5432", Plain: true, Existing: false), f.Fields[^2]);
            Assert.Equal(new EntryForm.FieldRow("secret2", "s3cr3t-two", Plain: false, Existing: false), f.Fields[^1]);

            f.Grid.Rows.Add("host", "again", false);                 // 与既有字段重名
            Assert.False(f.TryValidate(out problems));
            Assert.Contains(problems, p => p.Contains("duplicate field: host"));
        });
    }

    // ---------- 编辑：密码 / 元数据 / 改名 ----------

    [Fact]
    public void Edit_PasswordMismatch_Rejected_MetadataBlankClears()
    {
        OnWindows(() =>
        {
            using var f = EntryForm.Edit(Sample(), ["db"]);
            f.PassBox.Text = Strong;
            f.PassBox2.Text = Strong + "x";
            Assert.False(f.TryValidate(out var problems));
            Assert.Contains(problems, p => p.Contains("passwords do not match"));
            Assert.Null(f.NewPassword);

            using var f2 = EntryForm.Edit(Sample(), ["db"]);
            f2.TenantBox.Text = "   ";
            f2.UserBox.Text = "admin";
            Assert.True(f2.TryValidate(out problems), string.Join(" | ", problems));
            Assert.Null(f2.NewPassword);
            Assert.Null(f2.Tenant);                                  // 留空 = 清除
            Assert.Equal("admin", f2.Username);
        });
    }

    [Fact]
    public void Edit_PasswordWhitespaceOnly_Rejected()
    {
        OnWindows(() =>
        {
            using var f = EntryForm.Edit(Sample(), ["db"]);
            f.PassBox.Text = f.PassBox2.Text = "   ";
            Assert.False(f.TryValidate(out var problems));
            Assert.Contains(problems, p => p.Contains("password cannot be empty"));
        });
    }

    [Fact]
    public void Edit_Rename_CollisionRejected_ConfirmDeclineAborts()
    {
        OnWindows(() =>
        {
            using var f = EntryForm.Edit(Sample(), ["db", "db2"]);
            f.NameBox.Text = "db2";
            Assert.False(f.TryValidate(out var problems));
            Assert.Contains(problems, p => p.Contains("already exists"));

            f.NameBox.Text = "db3";
            EntryForm.HookConfirm = _ => false;
            Assert.False(f.TryValidate(out problems));
            Assert.Empty(problems);                                  // 用户在改名确认框选了否

            EntryForm.HookConfirm = _ => true;
            Assert.True(f.TryValidate(out _));
            Assert.True(f.Renamed);
            Assert.Equal("db3", f.EntryName);
        });
    }

    [Fact]
    public void Edit_InvalidNewName_Rejected()
    {
        OnWindows(() =>
        {
            using var f = EntryForm.Edit(Sample(), ["db"]);
            f.NameBox.Text = "prod.db";
            Assert.False(f.TryValidate(out var problems));
            Assert.Contains(problems, p => p.Contains("name:"));
        });
    }

    [Fact]
    public void Messages_FollowLanguage()
    {
        OnWindows(() =>
        {
            Loc.SetLang("zh");
            using var f = EntryForm.Edit(Sample(), ["db"]);
            f.PassBox.Text = Strong;
            f.PassBox2.Text = Strong + "x";
            Assert.False(f.TryValidate(out var problems));
            Assert.Contains(problems, p => p.Contains("两次输入不一致"));
        });
    }

    // ---------- 删除字段 ----------

    [Fact]
    public void RemoveEncryptedField_NeedsConfirmation_PlainFieldDoesNot()
    {
        OnWindows(() =>
        {
            using var f = EntryForm.Edit(Sample(), ["db"]);
            f.Grid.CurrentCell = Row(f, "token").Cells[0];
            EntryForm.HookConfirm = _ => false;
            f.RemoveCurrentRow();
            Assert.Single(f.Grid.Rows.Cast<DataGridViewRow>().Where(r => !r.IsNewRow && Convert.ToString(r.Cells[0].Value) == "token"));

            EntryForm.HookConfirm = _ => true;
            f.RemoveCurrentRow();
            Assert.DoesNotContain(f.Grid.Rows.Cast<DataGridViewRow>(), r => !r.IsNewRow && Convert.ToString(r.Cells[0].Value) == "token");

            f.Grid.CurrentCell = Row(f, "host").Cells[0];
            EntryForm.HookConfirm = _ => throw new InvalidOperationException("plain fields are removed without confirmation");
            f.RemoveCurrentRow();
            Assert.DoesNotContain(f.Grid.Rows.Cast<DataGridViewRow>(), r => !r.IsNewRow && Convert.ToString(r.Cells[0].Value) == "host");
        });
    }

    [Fact]
    public void Remove_NothingSelected_IsNoOp()
    {
        OnWindows(() =>
        {
            using var f = EntryForm.Edit(Sample(), ["db"]);
            EntryForm.HookConfirm = _ => throw new InvalidOperationException("must not confirm");
            f.RemoveCurrentRow();                                    // 当前行是新行 → 无操作
            Assert.Equal(3, f.Grid.Rows.Cast<DataGridViewRow>().Count(r => !r.IsNewRow));
        });
    }
}
