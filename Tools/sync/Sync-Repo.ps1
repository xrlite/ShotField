# 本地与远端一键同步
#
# 为什么要有：云端 AI 在 GitHub 分支上干活，本地只有 fetch/pull 之后才看得到；
# 本地不 push，云端也永远不知道本地改了什么。把这两个方向收成一条命令，减少漏同步。
#
# 用法：
#   powershell -NoProfile -ExecutionPolicy Bypass -File Tools/sync/Sync-Repo.ps1 -Pull
#   powershell -NoProfile -ExecutionPolicy Bypass -File Tools/sync/Sync-Repo.ps1 -Push -Message "feat(sp01): 说明"
#   ... -File Tools/sync/Sync-Repo.ps1 -Status
#
# 只做 git 动作，不编译、不打包、不碰 Library。
# 分支保护：art/w1-hero 要求 PR，但管理员可直推（GitHub 会记录 Bypassed rule violations）。

param(
    [switch]$Pull,
    [switch]$Push,
    [switch]$Status,
    [string]$Message = "",
    [string]$Branch = ""
)

$ErrorActionPreference = "Stop"
$RepoRoot = Split-Path (Split-Path $PSScriptRoot -Parent) -Parent
if (-not $Branch) { $Branch = (& git -C $RepoRoot branch --show-current).Trim() }

function Show-Status {
    & git -C $RepoRoot fetch origin --quiet
    Write-Output ("分支: " + $Branch)
    $counts = (& git -C $RepoRoot rev-list --left-right --count "origin/$Branch...HEAD" 2>$null)
    if ($LASTEXITCODE -eq 0 -and $counts) {
        $parts = $counts -split "\s+"
        Write-Output ("落后远端: " + $parts[0] + " 个提交")
        Write-Output ("领先远端: " + $parts[1] + " 个提交")
    }
    $dirty = @(& git -C $RepoRoot status --porcelain)
    Write-Output ("未提交改动: " + $dirty.Count + " 个文件")
    if ($dirty.Count -gt 0) { $dirty | Select-Object -First 10 | ForEach-Object { "   " + $_ } }
}

if ($Status -or (-not $Pull -and -not $Push)) {
    Show-Status
    if (-not $Pull -and -not $Push) { exit 0 }
}

if ($Pull) {
    & git -C $RepoRoot fetch origin
    & git -C $RepoRoot pull --ff-only origin $Branch
    if ($LASTEXITCODE -ne 0) {
        Write-Output "SYNC=ERROR 快进失败：本地有分叉。先处理冲突，不要 reset。"
        exit 3
    }
    Write-Output "SYNC=PULLED 已同步远端成果到本地"
}

if ($Push) {
    if (-not $Message) {
        Write-Output "SYNC=ERROR -Push 需要 -Message，例如 -Message \"fix(sp01): 说明\""
        exit 2
    }
    & git -C $RepoRoot add -A
    & git -C $RepoRoot commit -m $Message
    if ($LASTEXITCODE -ne 0) { Write-Output "SYNC=NOCHANGE 没有可提交的改动"; }
    & git -C $RepoRoot push origin $Branch
    if ($LASTEXITCODE -ne 0) { Write-Output "SYNC=ERROR 推送失败"; exit 3 }
    Write-Output "SYNC=PUSHED 本地改动已交给远端"
}
