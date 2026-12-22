#!/usr/bin/env bash
# 生成 GitHub Release 说明（输出到 stdout）：
#   模板 .github/RELEASE_TEMPLATE.md（双语通用段，{TAG} 占位）
#   + CHANGELOG.md 中 "## <TAG>" 段落（双语变更）
#   + 与上一标签的 Full Changelog 对比链接
# 用法：scripts/release-notes.sh <TAG> [--no-gui]
#   --no-gui  去掉 GUI 小节（0.9.0 之前的版本不含 GUI）
# 找不到变更段落时回退为提示语（不失败）。
set -euo pipefail

root="$(cd "$(dirname "$0")/.." && pwd)"
tag="${1:?usage: release-notes.sh <TAG> [--no-gui]}"
template="$root/.github/RELEASE_TEMPLATE.md"
changelog="$root/CHANGELOG.md"

# 变更段落："## <TAG>" 起、下一个 "## " 止（标题行本身不输出）
changes=$(awk -v tag="$tag" '/^## /{ p = ($2 == tag) } p && !/^## /' "$changelog")
if [ -z "$(printf '%s' "$changes" | tr -d '[:space:]')" ]; then
  changes=$(printf '**EN** — No changelog entry for this version; see the compare link below.\n\n**中文** —— 该版本暂无变更说明，见下方完整对比链接。\n')
fi

# 上一标签（线性历史）：取该标签父提交可触达的最近标签
prev=$(git -C "$root" describe --tags --abbrev=0 "$tag^" 2>/dev/null || true)
repo="${GITHUB_REPOSITORY:-$(git -C "$root" remote get-url origin 2>/dev/null | sed -E 's#.*github\.com[:/]##; s#\.git$##')}"
repo="${repo:-harry7988/pwhide}"

# ENVIRON 传参：避免 awk -v 解释值中的反斜杠转义（如 \uXXXX）
notes=$(changes="$changes" awk '{ if ($0 == "<!-- CHANGES -->") { print ENVIRON["changes"]; next } print }' "$template" | sed "s/{TAG}/$tag/g")
if [ "${2:-}" = "--no-gui" ]; then
  notes=$(printf '%s\n' "$notes" | awk '/^## /{ skip = ($0 ~ /^## .*Windows GUI/) } !skip')
fi
printf '%s\n' "$notes"
if [ -n "$prev" ]; then
  printf '\n**Full Changelog / 完整变更**: https://github.com/%s/compare/%s...%s\n' "$repo" "$prev" "$tag"
fi
