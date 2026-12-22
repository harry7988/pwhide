#!/usr/bin/env bash
# 由 win-encoding-matrix.ps1 调用（Git Bash / MSYS 环境；stdout 为管道，控制台代码页 936）。
# 断言用字节级检查："名称" 的 UTF-8 = e5 90 8d e7 a7 b0，GBK = c3 fb b3 c6。
dll="$1"; H="$2"
export PWHIDE_PASSPHRASE=ci-pass-123 PWHIDE_LANG=zh
unset PWHIDE_OUTPUT_ENCODING
hex() { od -An -tx1 | tr -d ' \n'; }
fail=0

# 1) 自动判定：MSYS 环境 + UTF-8 终端 → UTF-8（按控制台代码页 936 转码即乱码）
b=$(dotnet "$dll" --home "$H" list | hex)
case "$b" in
  *e5908de7a7b0*) echo "PASS git-bash-pipe: UTF-8";;
  *c3fbb3c6*) echo "FAIL git-bash-pipe: GBK output in a UTF-8 terminal (mojibake)"; fail=1;;
  *) echo "FAIL git-bash-pipe: unexpected bytes: $b"; fail=1;;
esac

# 2) doctor 报告判定信号
# 文案随 PWHIDE_LANG 变化，只匹配两种语言共有的 ASCII 片段
line=$(dotnet "$dll" --home "$H" doctor | grep -a -o 'Git Bash[^)]*MSYSTEM=[A-Za-z0-9]*')
if [ -n "$line" ]; then echo "PASS doctor: $line"; else echo "FAIL doctor: MSYS detection line missing"; fail=1; fi

# 3) 显式覆盖永远优先于环境识别
b2=$(PWHIDE_OUTPUT_ENCODING=gbk dotnet "$dll" --home "$H" list | hex)
case "$b2" in
  *c3fbb3c6*) echo "PASS override: PWHIDE_OUTPUT_ENCODING=gbk wins";;
  *) echo "FAIL override: expected GBK bytes, got $b2"; fail=1;;
esac

exit $fail
