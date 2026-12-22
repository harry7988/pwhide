#requires -Version 7.0
<#
.SYNOPSIS
  Windows 管道编码矩阵（CI 与本机均可重复运行；任一场景失败即非 0 退出）。

.DESCRIPTION
  把控制台代码页设为 936（中文 Windows 默认），验证 pwhide "stdout 为管道"时的自动编码决策：
    1) Git Bash（mintty）场景：stdout=管道 + 控制台代码页 936 + MSYS 环境 → 必须输出 UTF-8
       （终端按 UTF-8 解码；按代码页转码即用户反馈的乱码——0.11.0 前的实际缺陷）
    2) PowerShell 原生管道场景：无 POSIX 信号 → 必须按控制台代码页 936 转码
       （PowerShell 用 [Console]::OutputEncoding 解码原生命令输出；UTF-8 字节进 GBK 解码器同样乱码）
    3) 显式覆盖永远优先：PWHIDE_OUTPUT_ENCODING=gbk 时 Git Bash 下也输出 GBK
    4) doctor 报告实际采用的管道通道与判定信号

  断言用字节级检查（"名称" 的 UTF-8 = e5 90 8d e7 a7 b0，GBK = c3 fb b3 c6），不依赖日志本身的编码。

.EXAMPLE
  pwsh scripts/win-encoding-matrix.ps1
  pwsh scripts/win-encoding-matrix.ps1 -Dll dist\pwhide-win-x64\pwhide.exe -GitBash "C:\Program Files\Git\bin\bash.exe"
#>
param(
    [string]$Dll = "src\PwHide.Cli\bin\Debug\net10.0\pwhide.dll",
    [string]$GitBash = "C:\Program Files\Git\bin\bash.exe",
    [string]$VaultDir = "",
    [switch]$Child   # 内部：子进程场景（PowerShell 作为管道消费者），由主流程以新进程调用
)
$ErrorActionPreference = 'Continue'

if ($Child) {
    # 新进程：[Console]::OutputEncoding 在首次访问时取当前代码页（936），随后缓存——与真实会话一致
    $out = & dotnet $Dll --home $VaultDir list | Out-String
    $name = [string]([char]0x540D) + [string]([char]0x79F0)   # 名称
    if ($out.Contains($name)) { Write-Output 'PASS pwsh-pipe: decoded with console codepage'; exit 0 }
    Write-Output ("FAIL pwsh-pipe: decoded as [" + ($out -replace '[^\x20-\x7e]', '?') + "]")
    exit 1
}

$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
if (-not [IO.Path]::IsPathRooted($Dll)) { $Dll = Join-Path $root $Dll }
$Dll = (Resolve-Path $Dll).Path
if (-not (Test-Path $GitBash)) { throw "Git Bash not found: $GitBash (pass -GitBash <bash.exe>)" }
if (-not $VaultDir) { $VaultDir = Join-Path $env:TEMP ("pwhide-enc-" + [guid]::NewGuid().ToString('N')) }

$prevCp = [Console]::OutputEncoding.CodePage
$prevPw = $env:PWHIDE_PASSPHRASE; $prevLang = $env:PWHIDE_LANG; $prevOv = $env:PWHIDE_OUTPUT_ENCODING
$env:PWHIDE_LANG = 'zh'; $env:PWHIDE_PASSPHRASE = 'ci-pass-123'; $env:PWHIDE_OUTPUT_ENCODING = $null
$failed = $false
try {
    chcp 936 | Out-Null
    if ($LASTEXITCODE -ne 0) { throw "chcp 936 failed (exit $LASTEXITCODE)" }
    & dotnet $Dll --home $VaultDir init --no-harden | Out-Null
    if ($LASTEXITCODE -ne 0) { throw "pwhide init failed (exit $LASTEXITCODE)" }
    # 录入一条条目：断言目标是 list 表头里的 "名称"（UTF-8 = e5 90 8d e7 a7 b0，GBK = c3 fb b3 c6）
    'ci-secret-9' | & dotnet $Dll --home $VaultDir set db -u root --password-stdin | Out-Null
    if ($LASTEXITCODE -ne 0) { throw "pwhide set failed (exit $LASTEXITCODE)" }

    Write-Output "== 1) Git Bash (stdout=pipe, console codepage 936, MSYS environment) =="
    # 规范化为 LF 后放到临时文件再执行：不依赖检出时的换行配置（autocrlf=true 会把 .sh 变成 CRLF，bash 无法执行）
    $shScript = Join-Path $env:TEMP ("pwhide-enc-" + [guid]::NewGuid().ToString('N') + ".sh")
    [IO.File]::WriteAllText($shScript, ((Get-Content -Raw (Join-Path $PSScriptRoot 'win-encoding-gitbash.sh')) -replace "`r`n", "`n"))
    try {
        & $GitBash $shScript $Dll $VaultDir
        if ($LASTEXITCODE -ne 0) { $failed = $true }
    }
    finally { Remove-Item -Force $shScript -ErrorAction SilentlyContinue }

    Write-Output "== 2) PowerShell native pipeline (fresh process, console codepage 936) =="
    & pwsh -NoProfile -ExecutionPolicy Bypass -File $PSCommandPath -Child -Dll $Dll -VaultDir $VaultDir
    if ($LASTEXITCODE -ne 0) { $failed = $true }
}
finally {
    chcp $prevCp | Out-Null
    Remove-Item -Recurse -Force $VaultDir -ErrorAction SilentlyContinue
    $env:PWHIDE_PASSPHRASE = $prevPw; $env:PWHIDE_LANG = $prevLang; $env:PWHIDE_OUTPUT_ENCODING = $prevOv
}
if ($failed) { Write-Output 'FAIL windows pipe encoding matrix'; exit 1 }
Write-Output 'PASS windows pipe encoding matrix'
exit 0
