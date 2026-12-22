#!/usr/bin/env bash
# 生成 GitHub Release 说明（输出到 stdout）：
#   模板 .github/RELEASE_TEMPLATE.md（双语通用段，{TAG} 占位）
#   + CHANGELOG.md 中 "## <TAG>" 段落（双语变更）
#   + 与上一标签的 Full Changelog 对比链接
# 模板按"该标签发布时"的状态渲染——模板里的版本标记块：
#   <!-- since X.Y.Z -->  主分支内容（TAG >= X.Y.Z 时保留）
#   <!-- else [A.B.C] --> 替代内容（TAG < X.Y.Z 时保留；写了 A.B.C 则仅 TAG >= A.B.C 时保留）
#   <!-- /since -->
# 回填历史 release 时因此不会出现"当时还没有"的功能描述；当前版本自然全部保留。
# 用法：scripts/release-notes.sh <TAG>
# CHANGELOG.md 缺少该版本段落时非 0 退出（发布说明必须来自变更记录）。标签可带 v 前缀：匹配时忽略。
set -euo pipefail

root="$(cd "$(dirname "$0")/.." && pwd)"
tag="${1:?usage: release-notes.sh <TAG>}"
ver="${tag#v}"
template="$root/.github/RELEASE_TEMPLATE.md"
changelog="$root/CHANGELOG.md"

# 变更段落："## <TAG>" 起、下一个 "## " 止（标题行本身不输出）
changes=$(awk -v tag="$ver" '/^## /{ p = ($2 == tag) } p && !/^## /' "$changelog")
if [ -z "$(printf '%s' "$changes" | tr -d '[:space:]')" ]; then
  echo "error: CHANGELOG.md has no '## $ver' section - add it before releasing $tag" >&2
  exit 1
fi

# 上一标签（线性历史）：取该标签父提交可触达的最近标签
prev=$(git -C "$root" describe --tags --abbrev=0 "$tag^" 2>/dev/null || true)
[ -n "$prev" ] || prev=$(git -C "$root" describe --tags --abbrev=0 "$ver^" 2>/dev/null || true)

repo="${GITHUB_REPOSITORY:-}"
if [ -z "$repo" ]; then
  # 两步赋值：命令替换里的管道在 pipefail 下失败会让整条赋值失败（set -e 静默退出）
  url=$(git -C "$root" remote get-url origin 2>/dev/null || true)
  repo=$(printf '%s' "$url" | sed -E 's#.*github\.com[:/]##; s#\.git$##' || true)
fi
repo="${repo:-harry7988/pwhide}"

# ENVIRON 传参：避免 awk -v 解释值中的反斜杠转义（如 \uXXXX）。
# {TAG} 用 awk 做字面替换（sed 的替换侧对含 / 或 & 的标签需要转义）。
# 版本标记块用栈处理，允许嵌套（如 GUI 小节内的"编辑"条目）。
notes=$(changes="$changes" tag="$tag" ver="$ver" awk '
  function num(v,    a, n, i) { n = split(v, a, "."); for (i = n + 1; i <= 3; i++) a[i] = 0; return a[1] * 1000000 + a[2] * 1000 + a[3] }
  BEGIN { T = num(ENVIRON["ver"]); depth = 0 }
  {
    line = $0
    if (line ~ /^[ \t]*<!-- since [0-9.]+ -->[ \t]*$/) {
      v = line; sub(/^[ \t]*<!-- since /, "", v); sub(/[ \t]*-->[ \t]*$/, "", v)
      depth++; cond[depth] = (T >= num(v)); next
    }
    if (line ~ /^[ \t]*<!-- else([ \t]+[0-9.]+)?[ \t]*-->[ \t]*$/) {
      v = line; sub(/^[ \t]*<!-- else/, "", v); sub(/-->[ \t]*$/, "", v); gsub(/[ \t]/, "", v)
      cond[depth] = (!cond[depth]) && (v == "" || T >= num(v)); next
    }
    if (line ~ /^[ \t]*<!-- \/since -->[ \t]*$/) { depth--; next }
    ok = 1
    for (i = 1; i <= depth; i++) if (!cond[i]) ok = 0
    if (!ok) next
    if (line == "<!-- CHANGES -->") { print ENVIRON["changes"]; next }
    t = ENVIRON["tag"]; out = ""; rest = line
    while ((i = index(rest, "{TAG}")) > 0) { out = out substr(rest, 1, i - 1) t; rest = substr(rest, i + 5) }
    print out rest
  }' "$template")

# 0.2.0 之前项目名为 hpass
if [ "$(awk -v a="$ver" -v b=0.2.0 'BEGIN{ split(a,x,"."); split(b,y,"."); for(i=1;i<=3;i++) if (x[i]+0 != y[i]+0) { print (x[i]+0 < y[i]+0) ? "1" : "0"; exit } print "0" }')" = "1" ]; then
  notes=$(printf '%s\n' "$notes" | sed -e 's/pwhide/hpass/g' -e 's/PwHide/Hpass/g')
fi

printf '%s\n' "$notes"
if [ -n "$prev" ]; then
  printf '\n**Full Changelog / 完整变更**: https://github.com/%s/compare/%s...%s\n' "$repo" "$prev" "$tag"
fi
