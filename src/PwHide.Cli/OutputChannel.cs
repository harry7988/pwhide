using System.Runtime.InteropServices;
using System.Text;
using PwHide.Core;

namespace PwHide.Cli;

/// <summary>
/// pwhide 自身消息的输出通道（exec 子进程字节流不经此处，保持原样）。
///
/// 优先级：PWHIDE_OUTPUT_ENCODING 环境变量 &gt; home/output-encoding 文件（doctor --output-encoding 写入）&gt; 自动。
/// 取值：auto | utf8 | utf16 | gbk(=cp936) | json(=ascii，非 ASCII 一律转义为 \uXXXX，任何终端可读)。
///
/// 自动策略（Windows，以句柄真实类型为准，而非 IsOutputRedirected——PowerShell 会把子进程
/// stdout 接管为管道再用 [Console]::OutputEncoding 解码，恰与会话控制台代码页一致）：
///   控制台句柄   → WriteConsoleW 直写 UTF-16（与代码页无关、无损）
///   管道句柄     → 按调用方环境家族决定（见 DecidePipeEncoding）：
///                    MSYS/Git Bash、WSL、带 UTF-8 区域设置的 POSIX 环境 → UTF-8（这些终端按 UTF-8 解码；
///                    中文系统下其隐藏控制台代码页仍是 936，按代码页转码即乱码）；
///                    其余（cmd / PowerShell 原生管道）→ 按 GetConsoleOutputCP() 转码
///   文件/其他    → UTF-8（落盘无代码页语义）
/// 非 Windows：恒 UTF-8。
/// </summary>
public static class OutputChannel
{
    public const string EnvVar = "PWHIDE_OUTPUT_ENCODING";
    public const string FileName = "output-encoding";

    private static readonly UTF8Encoding Utf8NoBom = new(false);

    static OutputChannel() =>
        // InvariantGlobalization 下内置编码只有 UTF 系列；注册 CodePages 提供程序后
        // GBK(936) 等纯托管实现的代码页编码即可用（不依赖 ICU/NLS）
        Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);

    /// <summary>规范化用户取值；无效返回 null。空串视为未指定（null）。</summary>
    public static string? NormalizeOverride(string? raw) => raw switch
    {
        null or "" => null,
        "auto" => "auto",
        "utf8" or "utf-8" => "utf8",
        "utf16" or "utf16le" or "unicode" => "utf16",
        "gbk" or "cp936" or "gb2312" or "936" => "gbk",
        "json" or "ascii" => "json",
        _ => null,
    };

    private static Encoding EncodingFor(string mode) => mode switch
    {
        "utf16" => Encoding.Unicode,
        "gbk" => Encoding.GetEncoding(936),
        _ => Utf8NoBom,
    };

    /// <summary>创建 pwhide 消息写入器。isStdHandle：该流是否为进程标准输出/错误句柄（测试内存流恒 false）。</summary>
    public static TextWriter Create(Stream stream, bool stderr, bool isStdHandle, string home)
    {
        var (mode, _) = ResolveOverride(home);
        if (mode is not null and not "auto")
        {
            try
            {
                return mode == "json"
                    ? new AsciiEscapeWriter(new StreamWriter(stream, Utf8NoBom, 1024, leaveOpen: true) { AutoFlush = true })
                    : new StreamWriter(stream, EncodingFor(mode), 1024, leaveOpen: true) { AutoFlush = true };
            }
            catch (ArgumentException)
            {
                // 覆盖值所需编码在当前运行时不可用（理论不可达，CodePages 已注册）：回退自动
            }
        }

        if (!isStdHandle || !OperatingSystem.IsWindows()) return Utf8(stream);

        var handle = WindowsConsoleWriter.StdHandle(stderr);
        if (handle == 0 || handle == -1) return Utf8(stream);
        var fileType = WindowsConsoleWriter.FileType(handle);
        if (fileType == WindowsConsoleWriter.FileTypeChar)
            return new WindowsConsoleWriter(handle, stream);

        if (fileType == WindowsConsoleWriter.FileTypePipe)
        {
            // 管道消费者按哪种编码解码，取决于调用方环境家族（DecidePipeEncoding）：
            // 原生 cmd/PowerShell 管道 → 会话控制台代码页；Git Bash（mintty）/MSYS/WSL 等 UTF-8 终端 → UTF-8。
            // 显式覆盖（环境变量/doctor 配置）已在上方返回，永远优先于此自动判定
            var cp = GetConsoleOutputCP();
            if (!DecidePipeEncoding(cp, Environment.GetEnvironmentVariable).Utf8)
            {
                try { return new StreamWriter(stream, Encoding.GetEncoding((int)cp), 1024, leaveOpen: true) { AutoFlush = true }; }
                catch (ArgumentException) { }   // 不可映射的代码页：回退 UTF-8
            }
        }
        return Utf8(stream);
    }

    /// <summary>
    /// 管道句柄的自动编码决策（纯函数，env 为环境变量读取器，便于跨平台测试）。
    /// 返回 (是否 UTF-8, 判定信号)。规则按序：
    ///   无控制台会话（CP=0）或控制台代码页已是 65001        → UTF-8
    ///   MSYSTEM 非空（Git Bash / MSYS2：mintty 按 UTF-8 解码）→ UTF-8
    ///   WSL_DISTRO_NAME 非空（WSL interop，管道通向 Linux 侧）→ UTF-8
    ///   POSIX 区域设置（LC_ALL &gt; LC_CTYPE &gt; LANG）声明 UTF-8 且设置了 TERM（Cygwin 等 POSIX 模拟环境）→ UTF-8
    ///   其余 → 控制台代码页（cmd / PowerShell 原生管道：PowerShell 用 [Console]::OutputEncoding 解码）
    /// TERM 必须与 UTF-8 区域设置同时出现：cmd/PowerShell 不设 TERM，这样用户全局设过 LANG=*.UTF-8
    /// 时不会误判原生管道消费者（UTF-8 字节进 GBK 解码器同样乱码）。
    /// </summary>
    internal static (bool Utf8, string Signal) DecidePipeEncoding(uint consoleCp, Func<string, string?> env)
    {
        if (consoleCp == 0) return (true, "no-console");
        if (consoleCp == 65001) return (true, "cp65001");
        if (!string.IsNullOrEmpty(env("MSYSTEM"))) return (true, "MSYSTEM");
        if (!string.IsNullOrEmpty(env("WSL_DISTRO_NAME"))) return (true, "WSL_DISTRO_NAME");
        var locale = EffectiveLocale(env);
        if (locale is not null && locale.Value.Value.Contains("utf", StringComparison.OrdinalIgnoreCase)
            && !string.IsNullOrEmpty(env("TERM")))
            return (true, "locale");
        return (false, "");
    }

    /// <summary>POSIX 区域设置的有效取值：LC_ALL &gt; LC_CTYPE &gt; LANG（返回来源变量名与值；都未设置为 null）。</summary>
    internal static (string Var, string Value)? EffectiveLocale(Func<string, string?> env)
    {
        foreach (var name in new[] { "LC_ALL", "LC_CTYPE", "LANG" })
            if (env(name) is { Length: > 0 } value)
                return (name, value);
        return null;
    }

    /// <summary>管道通道的决策描述（doctor 用；en/zh 双语对，调用方按当前语言取用）。</summary>
    private static (string En, string Zh) DescribePipe(Func<string, string?> env, uint cp)
    {
        var (utf8, signal) = DecidePipeEncoding(cp, env);
        if (!utf8)
            return ($"transcoded by console codepage {cp} (PowerShell decodes with [Console]::OutputEncoding)",
                    $"按控制台代码页 {cp} 转码（PowerShell 按 [Console]::OutputEncoding 解码）");
        var locale = EffectiveLocale(env) ?? ("LANG", "");
        return signal switch
        {
            "no-console" => ("UTF-8 (no console session, codepage unavailable)", "UTF-8（无控制台会话，无法取代码页）"),
            "cp65001" => ("UTF-8 (console codepage 65001)", "UTF-8（控制台代码页 65001）"),
            "MSYSTEM" => ($"UTF-8 (MSYS/Git Bash environment detected: MSYSTEM={env("MSYSTEM")})",
                          $"UTF-8（检测到 MSYS/Git Bash 环境：MSYSTEM={env("MSYSTEM")}）"),
            "WSL_DISTRO_NAME" => ($"UTF-8 (WSL interop detected: WSL_DISTRO_NAME={env("WSL_DISTRO_NAME")})",
                                  $"UTF-8（检测到 WSL interop：WSL_DISTRO_NAME={env("WSL_DISTRO_NAME")}）"),
            _ => ($"UTF-8 (POSIX environment with UTF-8 locale detected: {locale.Var}={locale.Value})",
                  $"UTF-8（检测到带 UTF-8 区域设置的 POSIX 环境：{locale.Var}={locale.Value}）"),
        };
    }

    private static StreamWriter Utf8(Stream s) =>
        new(s, Utf8NoBom, 1024, leaveOpen: true) { AutoFlush = true };

    /// <summary>解析覆盖配置（环境变量优先于文件）。返回 (规范值或 null, 来源描述)。</summary>
    public static (string? Mode, string Source) ResolveOverride(string home)
    {
        var env = Environment.GetEnvironmentVariable(EnvVar);
        var normalized = NormalizeOverride(env);
        if (env is not null && normalized is null)
            return (null, Loc.T($"env {EnvVar}={env} invalid (allowed auto|utf8|utf16|gbk|json), ignored", $"环境变量 {EnvVar}={env} 无效（可用 auto|utf8|utf16|gbk|json），已忽略"));
        if (normalized is not null)
            return (normalized, Loc.T($"env {EnvVar}={normalized}", $"环境变量 {EnvVar}={normalized}"));
        try
        {
            var file = Path.Combine(home, FileName);
            if (File.Exists(file))
            {
                normalized = NormalizeOverride(File.ReadAllText(file).Trim());
                if (normalized is not null)
                    return (normalized, Loc.T($"file {file}: {normalized}", $"配置文件 {file}：{normalized}"));
                return (null, Loc.T($"config file {file} invalid, ignored", $"配置文件 {file} 内容无效，已忽略"));
            }
        }
        catch (IOException) { }
        return (null, Loc.T("auto", "自动"));
    }

    /// <summary>doctor 用的输出通道诊断行。</summary>
    public static List<string> Describe(string home, bool stderr = false)
    {
        var lines = new List<string>();
        var (mode, source) = ResolveOverride(home);
        lines.Add(Loc.T($"output encoding : {source}", $"输出编码 : {source}"));
        if (mode is not null and not "auto")
        {
            lines.Add(Loc.T($"output channel : manual ({mode})", $"输出通道 : 手工指定（{mode}）"));
            return lines;
        }
        if (!OperatingSystem.IsWindows())
        {
            lines.Add(Loc.T("output channel : UTF-8 (always UTF-8 outside Windows)", "输出通道 : UTF-8（非 Windows 恒 UTF-8）"));
            return lines;
        }
        var handle = WindowsConsoleWriter.StdHandle(stderr);
        var ft = handle == 0 || handle == -1 ? 0 : WindowsConsoleWriter.FileType(handle);
        var cp = GetConsoleOutputCP();
        var channel = ft switch
        {
            WindowsConsoleWriter.FileTypeChar => Loc.T("console -> WriteConsoleW direct (codepage-independent)", "控制台 → WriteConsoleW 直写（与代码页无关）"),
            WindowsConsoleWriter.FileTypePipe => Loc.T($"pipe -> {DescribePipe(Environment.GetEnvironmentVariable, cp).En}", $"管道 → {DescribePipe(Environment.GetEnvironmentVariable, cp).Zh}"),
            _ => Loc.T("file redirect -> UTF-8", "文件重定向 → UTF-8"),
        };
        lines.Add(Loc.T($"output channel : {channel}", $"输出通道 : {channel}"));
        return lines;
    }

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern uint GetConsoleOutputCP();
}

/// <summary>
/// json/ascii 模式：非 ASCII 与控制字符一律转义为 \uXXXX，纯 ASCII 字节流在任何终端/管道下都不会乱码（终极兜底）。
/// 换行与制表符保持字面，保证可读性。
/// </summary>
public sealed class AsciiEscapeWriter(TextWriter inner) : TextWriter
{
    public override Encoding Encoding => inner.Encoding;

    public override void Write(char value)
    {
        if (value is '\n' or '\t') { inner.Write(value); return; }
        if (value < 0x20 || value > 0x7E)
        {
            inner.Write("\\u");
            inner.Write(((int)value).ToString("x4"));
        }
        else inner.Write(value);
    }

    public override void Write(string? value)
    {
        if (string.IsNullOrEmpty(value)) return;
        foreach (var ch in value) Write(ch);
    }

    public override void Write(char[] buffer, int index, int count)
    {
        for (var i = index; i < index + count; i++) Write(buffer[i]);
    }
}
