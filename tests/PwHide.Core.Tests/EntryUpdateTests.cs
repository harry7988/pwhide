using PwHide.Core;
using Xunit;

namespace PwHide.Core.Tests;

/// <summary>
/// Vault.Update（GUI 编辑事务）契约：密码与加密字段"只能覆盖"（null 密码/空值 = 原密文逐字节不变）、
/// 元数据留空即清除、字段全集语义（未列出即移除）、重命名重加密、校验先于改动。
/// </summary>
public class EntryUpdateTests : IDisposable
{
    private readonly TempHome _home = new();
    public void Dispose() => _home.Dispose();

    private const string Pass = "correct horse battery";

    /// <summary>条目 db：密码 + 加密字段 api_key/token + 明文字段 host；另有条目 db2 供重名测试。</summary>
    private void Seed()
    {
        using var v = Vault.Create(_home.Dir, Pass);
        var e = v.GetOrAdd("db", "database", "root", "prod");
        v.SetPassword(e, "S3cret!");
        v.SetField(e, "api_key", "ak-9");
        v.SetField(e, "token", "tok-7");
        v.SetPlainField(e, "host", "127.0.0.1");
        v.Save();
        var other = v.GetOrAdd("db2", null, null, null);
        v.SetPassword(other, "Other-pw-1");
        v.Save();
    }

    private Vault OpenUnlocked()
    {
        var v = Vault.Open(_home.Dir);
        v.Unlock(Pass);
        return v;
    }

    private static (string Nonce, string Ct) CtOf(VaultEntry e) => (e.Nonce, e.Ct);
    private static (string Nonce, string Ct) FieldCtOf(VaultEntry e, string f) =>
        (e.Fields.First(x => x.Name == f).Nonce, e.Fields.First(x => x.Name == f).Ct);

    [Fact]
    public void Metadata_BlankClears_NonBlankSets()
    {
        Seed();
        using var v = OpenUnlocked();
        v.Update("db", null, "pgsql", "admin", null, null,
                 [new("api_key", "", false), new("token", "", false), new("host", "10.0.0.1", true)]);
        v.Save();
        using var again = Vault.Open(_home.Dir);
        var e = again.Find("db")!;
        Assert.Equal("pgsql", e.Type);
        Assert.Equal("admin", e.Username);
        Assert.Null(e.Tenant);   // null = 清除
    }

    [Fact]
    public void Password_Null_KeepsCiphertextByteIdentical()
    {
        Seed();
        using var v = OpenUnlocked();
        var before = CtOf(v.Find("db")!);
        v.Update("db", null, "database", "root", "prod", null, []);
        Assert.Equal(before, CtOf(v.Find("db")!));
        Assert.Equal("S3cret!", v.DecryptPassword(v.Find("db")!));
    }

    [Fact]
    public void Password_Overwritten_WhenProvided()
    {
        Seed();
        using var v = OpenUnlocked();
        v.Update("db", null, null, null, null, "N3w-pw-22", []);
        Assert.Equal("N3w-pw-22", v.DecryptPassword(v.Find("db")!));
        Assert.NotEqual("S3cret!", v.DecryptPassword(v.Find("db")!));
    }

    [Fact]
    public void EncryptedField_EmptyValue_KeepsCiphertext()
    {
        Seed();
        using var v = OpenUnlocked();
        var before = FieldCtOf(v.Find("db")!, "api_key");
        v.Update("db", null, null, null, null, null, [new("api_key", "", false)]);
        var after = FieldCtOf(v.Find("db")!, "api_key");
        Assert.Equal(before, after);
        Assert.Equal("ak-9", v.DecryptField(v.Find("db")!, "api_key"));
    }

    [Fact]
    public void EncryptedField_Overwritten_WhenValueProvided()
    {
        Seed();
        using var v = OpenUnlocked();
        v.Update("db", null, null, null, null, null, [new("api_key", "ak-NEW", false)]);
        Assert.Equal("ak-NEW", v.DecryptField(v.Find("db")!, "api_key"));
    }

    [Fact]
    public void UnlistedFields_Removed_BothKinds()
    {
        Seed();
        using var v = OpenUnlocked();
        // 仅保留 api_key（空值=保持）；token（加密）与 host（明文）未列出 → 移除
        v.Update("db", null, null, null, null, null, [new("api_key", "", false)]);
        var e = v.Find("db")!;
        Assert.Equal(new[] { "api_key" }, e.Fields.Select(f => f.Name));
        Assert.Empty(e.PlainFields);
    }

    [Fact]
    public void PlainField_Edited_AndTrimmed()
    {
        Seed();
        using var v = OpenUnlocked();
        v.Update("db", null, null, null, null, null,
                 [new("api_key", "", false), new("token", "", false), new("host", "  db.internal  ", true)]);
        Assert.Equal("db.internal", v.Find("db")!.PlainFields["host"]);
    }

    [Fact]
    public void NewFields_Added_EncryptedAndPlain()
    {
        Seed();
        using var v = OpenUnlocked();
        v.Update("db", null, null, null, null, null,
                 [new("api_key", "", false), new("token", "", false), new("host", "127.0.0.1", true),
                  new("port", "5432", true), new("secret2", "s3cr3t-two", false)]);
        var e = v.Find("db")!;
        Assert.Equal("5432", e.PlainFields["port"]);
        Assert.Equal("s3cr3t-two", v.DecryptField(e, "secret2"));
    }

    [Fact]
    public void Field_StorageSwitch_ByRowKind()
    {
        Seed();
        using var v = OpenUnlocked();
        // 明文 host → 加密（带值）；加密 token → 明文（带值，用户重新输入）；二者互斥不共存
        v.Update("db", null, null, null, null, null,
                 [new("api_key", "", false), new("token", "tok-7", true), new("host", "127.0.0.1", false)]);
        var e = v.Find("db")!;
        Assert.Equal(new[] { "api_key", "host" }, e.Fields.Select(f => f.Name));
        Assert.Equal(new[] { "token" }, e.PlainFields.Keys);
        Assert.Equal("127.0.0.1", v.DecryptField(e, "host"));
        Assert.Equal("tok-7", e.PlainFields["token"]);
    }

    [Fact]
    public void Rename_Reencrypts_UnderNewName()
    {
        Seed();
        using var v = OpenUnlocked();
        var (oldNonce, oldCt) = CtOf(v.Find("db")!);
        v.Update("db", "prod-db", null, null, null, null,
                 [new("api_key", "", false), new("token", "", false), new("host", "127.0.0.1", true)]);
        Assert.Null(v.Find("db"));
        var e = v.Find("prod-db")!;
        Assert.NotEqual((oldNonce, oldCt), CtOf(e));   // AAD 换名 → 密文必然重加密
        Assert.Equal("S3cret!", v.DecryptPassword(e));
        Assert.Equal("ak-9", v.DecryptField(e, "api_key"));
        Assert.Equal("{{prod-db}}", Vault.Token(e.Name, null));
    }

    [Fact]
    public void Rename_Collision_Rejected_NoMutation()
    {
        Seed();
        using var v = OpenUnlocked();
        var before = CtOf(v.Find("db")!);
        var ex = Assert.Throws<VaultException>(() => v.Update("db", "db2", null, null, null, null, []));
        Assert.Contains("db2", ex.Message);
        Assert.Equal(before, CtOf(v.Find("db")!));     // 校验先于改动：条目原样
        Assert.NotNull(v.Find("db"));
        Assert.Equal("S3cret!", v.DecryptPassword(v.Find("db")!));
    }

    [Fact]
    public void ValidationFailure_LeavesEntryUntouched()
    {
        Seed();
        using var v = OpenUnlocked();
        var e = v.Find("db")!;
        var before = (CtOf(e), FieldCtOf(e, "api_key"), e.Fields.Count, e.PlainFields.Count);
        Assert.Throws<UsageException>(() => v.Update("db", null, "changed-type", "changed-user", null, "N3w-pw",
            [new("api_key", "x", false), new("api_key", "y", false)]));   // 重复字段名
        var after = (CtOf(e), FieldCtOf(e, "api_key"), e.Fields.Count, e.PlainFields.Count);
        Assert.Equal(before, after);
        Assert.Equal("database", e.Type);              // 元数据未被改动
        Assert.Equal("root", e.Username);
        Assert.Equal("S3cret!", v.DecryptPassword(e));  // 密码未被覆盖
    }

    [Fact]
    public void EncryptedField_EmptyValue_NotExisting_Rejected()
    {
        Seed();
        using var v = OpenUnlocked();
        Assert.Throws<UsageException>(() => v.Update("db", null, null, null, null, null,
            [new("api_key", "", false), new("token", "", false), new("ghost", "", false)]));
    }

    [Fact]
    public void PlainField_EmptyValue_Rejected()
    {
        Seed();
        using var v = OpenUnlocked();
        Assert.Throws<UsageException>(() => v.Update("db", null, null, null, null, null,
            [new("api_key", "", false), new("token", "", false), new("host", "   ", true)]));
    }

    [Fact]
    public void InvalidFieldName_Rejected()
    {
        Seed();
        using var v = OpenUnlocked();
        Assert.Throws<UsageException>(() => v.Update("db", null, null, null, null, null, [new("bad.name", "x", true)]));
        Assert.Throws<UsageException>(() => v.Update("db", null, null, null, null, null, [new("user", "x", true)]));
        Assert.Throws<UsageException>(() => v.Update("db", "bad.name", null, null, null, null, []));
    }

    [Fact]
    public void NonexistentEntry_Rejected()
    {
        Seed();
        using var v = OpenUnlocked();
        Assert.Throws<VaultException>(() => v.Update("nope", null, null, null, null, null, []));
    }

    [Fact]
    public void PasswordlessEntry_Rename_Succeeds_AndCanBeRenamedWithNewPasswordInOneEdit()
    {
        using var v = Vault.Create(_home.Dir, Pass);
        var e = v.GetOrAdd("bare", null, null, null);
        v.SetPlainField(e, "host", "h");
        v.Save();
        Assert.Equal("", e.Ct);

        v.Rename("bare", "bare2");           // 旧行为：抛"尚未设置密码"；现：只搬元数据
        Assert.Null(v.Find("bare"));
        Assert.Equal("", v.Find("bare2")!.Ct);
        Assert.Equal("h", v.Find("bare2")!.PlainFields["host"]);

        v.Update("bare2", "bare3", "ssh", null, null, "N3w-pw-22", [new("host", "h", true)]);
        Assert.Equal("N3w-pw-22", v.DecryptPassword(v.Find("bare3")!));
        Assert.Equal("ssh", v.Find("bare3")!.Type);
    }

    [Fact]
    public void SavedAndReopened_DecryptsUnderNewIdentity()
    {
        Seed();
        using (var v = OpenUnlocked())
        {
            v.Update("db", "prod-db", "pgsql", "admin", null, "N3w-pw-22",
                     [new("api_key", "ak-NEW", false), new("host", "10.0.0.1", true)]);
            v.Save();
        }
        using var again = Vault.Open(_home.Dir);
        again.Unlock(Pass);
        var e = again.Find("prod-db")!;
        Assert.Equal("N3w-pw-22", again.DecryptPassword(e));
        Assert.Equal("ak-NEW", again.DecryptField(e, "api_key"));
        Assert.Equal("pgsql", e.Type);
        Assert.Null(e.Tenant);
        Assert.Equal(new[] { "api_key" }, e.Fields.Select(f => f.Name));   // token 已移除
    }
}
