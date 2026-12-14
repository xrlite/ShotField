# 本地 → 云端上下文同步
#
# 为什么要有：云端 AI 只能读仓库，而权威上下文在 F:\pico\05_验证记录\activeContext.md（仓库外）。
# 本脚本把该文件最近 N 条「## 」小节提炼进 Docs/STATE.md 的 AUTO 区块，让云端拿到同一份真相源。
#
# 只改 AUTO 区块，不动 STATE.md 的手写部分；默认不提交，加 -Push 才建分支并推送。
#
# 用法：
#   powershell -NoProfile -ExecutionPolicy Bypass -File Tools/sync/Sync-State.ps1
#   ... -File Tools/sync/Sync-State.ps1 -Take 5
#   ... -File Tools/sync/Sync-State.ps1 -Push      # 建 docs/state-sync-时间戳 分支并推送，打印 PR 链接
#
# PowerShell 5.1 无 BOM 时按 ANSI 解析本文件，中文会变乱码；本文件以 UTF-8 BOM 保存。

param(
    [string]$StatePath = "",
    [string]$ContextPath = "F:\pico\05_验证记录\activeContext.md",
    [int]$Take = 3,
    [int]$MaxLines = 24,
    [switch]$Push
)

$ErrorActionPreference = "Stop"
$RepoRoot = Split-Path (Split-Path $PSScriptRoot -Parent) -Parent
if (-not $StatePath) { $StatePath = Join-Path $RepoRoot "Docs\STATE.md" }

if (-not (Test-Path -LiteralPath $ContextPath)) {
    Write-Output ("SYNC=ERROR 找不到本地上下文: " + $ContextPath)
    exit 2
}
if (-not (Test-Path -LiteralPath $StatePath)) {
    Write-Output ("SYNC=ERROR 找不到 STATE: " + $StatePath)
    exit 2
}

# 按「## 」切小节；文件是倒序的，第一块就是最新。
$lines = Get-Content -LiteralPath $ContextPath -Encoding UTF8
$sections = New-Object System.Collections.ArrayList
$cur = $null
foreach ($ln in $lines) {
    if ($ln -match '^##\s') {
        if ($null -ne $cur) { [void]$sections.Add($cur) }
        $cur = New-Object System.Collections.ArrayList
    }
    if ($null -ne $cur) { [void]$cur.Add($ln) }
}
if ($null -ne $cur) { [void]$sections.Add($cur) }

if ($sections.Count -eq 0) {
    Write-Output "SYNC=ERROR 上下文里没有 ## 小节"
    exit 2
}

$chunks = @()
for ($i = 0; $i -lt [Math]::Min($Take, $sections.Count); $i++) {
    # 降一级标题，避免和 STATE.md 的「## 7」同级
    $body = @($sections[$i] | ForEach-Object { if ($_ -match '^##\s') { '#' + $_ } else { $_ } })
    # 去掉尾部空行与 --- 分隔线，否则拼接后会出现重复分隔
    $last = $body.Count - 1
    while ($last -ge 0 -and ($body[$last].Trim() -eq "" -or $body[$last].Trim() -eq "---")) { $last-- }
    if ($last -lt 0) { continue }
    $body = @($body[0..$last])
    if ($body.Count -gt $MaxLines) {
        $body = @($body[0..($MaxLines - 1)]) + @("", "> （已截断，完整内容见本地 activeContext.md）")
    }
    $chunks += ($body -join "`n").TrimEnd()
}

$block = @()
$block += "<!-- AUTO:BEGIN -->"
$block += "> 本节由 Tools/sync/Sync-State.ps1 自动生成，来源 05_验证记录/activeContext.md 最近 $($chunks.Count) 条，勿手改。"
$block += ""
$block += ($chunks -join "`n`n---`n`n")
$block += "<!-- AUTO:END -->"
$blockText = ($block -join "`n")

$state = Get-Content -LiteralPath $StatePath -Encoding UTF8 -Raw
$pattern = '(?s)<!-- AUTO:BEGIN -->.*?<!-- AUTO:END -->'
if ($state -notmatch $pattern) {
    Write-Output "SYNC=ERROR STATE.md 缺少 <!-- AUTO:BEGIN --> / <!-- AUTO:END --> 标记"
    exit 2
}

$evaluator = [System.Text.RegularExpressions.MatchEvaluator] { param($m) $blockText }
$updated = [regex]::Replace($state, $pattern, $evaluator, 1)

if ($updated -eq $state) {
    Write-Output "SYNC=NOCHANGE STATE.md 已是最新"
    exit 0
}

[System.IO.File]::WriteAllText($StatePath, $updated, (New-Object System.Text.UTF8Encoding($false)))
Write-Output ("SYNC=OK 已写入 " + $StatePath + "（" + $chunks.Count + " 条）")

if (-not $Push) {
    Write-Output "提示：加 -Push 可建分支并推送，随后按打印的链接提 PR。"
    exit 0
}

$branch = "docs/state-sync-" + (Get-Date -Format 'yyyyMMdd-HHmm')
& git -C $RepoRoot checkout -b $branch
if ($LASTEXITCODE -ne 0) { Write-Output "SYNC=ERROR 建分支失败"; exit 3 }
& git -C $RepoRoot add -- "Docs/STATE.md"
& git -C $RepoRoot commit -m "docs(state): 同步云端上下文（自动生成）"
if ($LASTEXITCODE -ne 0) { Write-Output "SYNC=ERROR 提交失败"; exit 3 }
& git -C $RepoRoot push -u origin $branch
if ($LASTEXITCODE -ne 0) { Write-Output "SYNC=ERROR 推送失败"; exit 3 }

$url = "https://github.com/xrlite/ShotField/compare/art/w1-hero..." + $branch + "?expand=1"
Write-Output ("SYNC=PUSHED 分支 " + $branch)
Write-Output ("提 PR: " + $url)
