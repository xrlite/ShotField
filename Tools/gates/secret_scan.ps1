# ShotField credential-leak gate (secret_scan)
#
# Why this exists: AGENTS rule 7 keeps binaries out of git, and .gitignore keeps the local
# credential file out of git. Neither of them stops Unity from packing Assets/Resources/**
# into the APK. So "no key in git" is NOT the right criterion -- the right criterion is
# "no key in any artifact we ship". This script checks both.
#
# PowerShell 5.1 reads .ps1 as ANSI when there is no BOM, which turns Chinese literals into
# mojibake and breaks parsing. This file is therefore deliberately ASCII-only; numbered
# workspace folders are resolved by wildcard instead of by name.
#
# Usage (replace the path with this script's location):
#   powershell -NoProfile -ExecutionPolicy Bypass -File <path-to>/secret_scan.ps1
#   powershell -File <path-to>/secret_scan.ps1 -Targets resources
#   powershell -File <path-to>/secret_scan.ps1 -Targets tracked,resources -Strict   # exit 1 on hit
#
# Output prints only the first 8 characters of any match. Never log the full value.

param(
    [string[]]$Targets = @("tracked", "resources", "apks"),
    [switch]$Strict
)

$ErrorActionPreference = "Stop"
Add-Type -AssemblyName System.IO.Compression.FileSystem

# -Targets 从外部（bash / -Command）传进来时常常是单条 "a,b" 字符串而不是数组；
# 另外 switch 匹配不到的目标会被静默跳过，于是「什么都没扫」也会打印 PASS。
# 这里先拆逗号，再把未知目标当错误，杜绝空扫假绿。
$Targets = @((($Targets -join ",") -split "[,; ]+") | Where-Object { $_ } | ForEach-Object { $_.ToLower() })
$Known = @("tracked", "resources", "apks", "logs")
foreach ($t in $Targets) {
    if ($Known -notcontains $t) {
        Write-Output ("SECRET-SCAN=ERROR unknown target: " + $t + " (known: " + ($Known -join ",") + ")")
        exit 2
    }
}
if ($Targets.Count -eq 0) { $Targets = $Known }
$planned = @($Targets)

# Resolve both supported locations: Tools/gates inside the repo, or the 04_Project gate mirror.
$SourceRepo = Split-Path -Parent (Split-Path -Parent $PSScriptRoot)
$MirrorRepo  = Join-Path (Split-Path -Parent $PSScriptRoot) "ShotField"
if (Test-Path -LiteralPath (Join-Path $SourceRepo "Assets/Scenes/SC01_Main.unity")) {
    $RepoRoot = $SourceRepo
} elseif (Test-Path -LiteralPath (Join-Path $MirrorRepo "Assets/Scenes/SC01_Main.unity")) {
    $RepoRoot = $MirrorRepo
} else {
    Write-Output "SECRET-SCAN=ERROR cannot locate ShotField project root from script location"
    exit 2
}
$ProjectRoot = Split-Path -Parent $RepoRoot           # .../04_Project
$Workspace   = Split-Path -Parent $ProjectRoot        # workspace root

$Patterns = @(
    'sk-[A-Za-z0-9_\-]{20,}',
    'tsk_[A-Za-z0-9_\-]{20,}',
    'ghp_[A-Za-z0-9_\-]{20,}',
    'github_pat_[A-Za-z0-9_\-]{20,}',
    'xoxb-[A-Za-z0-9_\-]{20,}',
    'AIza[0-9A-Za-z_\-]{30,}',
    'ark-[a-f0-9]{24,}',
    'Bearer\s+[A-Za-z0-9_\-\.]{20,}',
    'eyJ[A-Za-z0-9_\-]{10,}\.[A-Za-z0-9_\-]{10,}',
    '(?i)(?<![A-Za-z])(secret|token|apikey|api_key|authorization)[ \t]*[:=][ \t]*(?:"[^"\s]{16,}"|''[^''\s]{16,}''|(?=[A-Za-z0-9_-]*\d)[A-Za-z0-9_-]{16,31}|[A-Za-z0-9_-]{32,})'
)
$Rx = [regex]($Patterns -join '|')

# Exact synthetic values used by the negative scanner test. They are not credentials.
# Keep the pieces split so this allowlist does not itself trip the scanner.
$FixtureTokens = @(("sk-" + "AbCdEfGhIjKlMnOpQrStUvWxYz1234"), ("tsk_" + "1234567890abcdefghijklmno"))
$FixtureAssignments = @($FixtureTokens | ForEach-Object {
    $value = $_.Substring(0, [Math]::Min(31, $_.Length))
    "apiKey = " + $value
})

$hits = New-Object System.Collections.ArrayList
$script:scanned = 0
$script:suppressedMetadata = 0

# IL2CPP's global string table contains one synthetic 92-character dictionary literal
# beginning with "sk-". It is not an API key and is byte-identical across all project
# builds. Keep this exemption exact: location + SHA-256, never a prefix or broad glob.
$KnownMetadataFalsePositiveSha256 = "e0f625bc23106b391f22d79fad6a5688bc6946c9e512ad1c41228b9e870e5464"

function Test-Bytes([string]$scope, [string]$path, [byte[]]$bytes) {
    $text = [System.Text.Encoding]::UTF8.GetString($bytes)
    foreach ($m in $Rx.Matches($text)) {
        $v = $m.Value
        if ($scope -like "apk:*" -and $path -like "*!assets/bin/Data/Managed/Metadata/global-metadata.dat") {
            $sha = [System.Security.Cryptography.SHA256]::Create()
            try {
                $digest = [System.BitConverter]::ToString($sha.ComputeHash([System.Text.Encoding]::UTF8.GetBytes($v))).Replace('-', '').ToLowerInvariant()
                if ($digest -eq $KnownMetadataFalsePositiveSha256) {
                    $script:suppressedMetadata++
                    continue
                }
            } finally {
                $sha.Dispose()
            }
        }
        $isFixture = $scope -eq "git-tracked" -and
            $path.Replace('\', '/').Contains('/Tools/tests/e2e/') -and
            (($FixtureTokens + $FixtureAssignments) -contains $v)
        if ($isFixture) { continue }
        $masked = if ($v.Length -gt 8) { $v.Substring(0, 8) + '***' } else { '***' }
        $line = ($text.Substring(0, $m.Index) -split "`n").Count
        [void]$hits.Add([pscustomobject]@{ Scope = $scope; File = $path; Line = $line; Key = $masked })
    }
}

function Test-File([string]$scope, [string]$path) {
    if (-not (Test-Path -LiteralPath $path -PathType Leaf)) { return }
    $item = Get-Item -LiteralPath $path
    if ($item.Length -gt 300MB) { return }
    $script:scanned++
    if ($item.Name -ieq "ai_credentials.json") {
        [void]$hits.Add([pscustomobject]@{ Scope = $scope; File = $path; Line = 1; Key = "forbidden-credential-file" })
        return
    }
    try { $bytes = [System.IO.File]::ReadAllBytes($path) } catch { return }
    Test-Bytes $scope $path $bytes
}

function Resolve-NumberedDir([string]$prefix) {
    $cands = @(Get-ChildItem -LiteralPath $Workspace -Directory -ErrorAction SilentlyContinue |
        Where-Object { $_.Name -like ($prefix + '_*') } |
        Sort-Object Name)
    if ($cands.Count -eq 0) { return $null }
    if ($prefix -eq "05") {
        $exact05 = "05_" + [char]0x9A8C + [char]0x8BC1 + [char]0x8BB0 + [char]0x5F55
        $hit = $cands | Where-Object { $_.Name -eq $exact05 } | Select-Object -First 1
        if (-not $hit) {
            $hit = $cands | Where-Object {
                (Test-Path -LiteralPath (Join-Path $_.FullName "activeContext.md")) -or
                (Test-Path -LiteralPath (Join-Path $_.FullName "CHANGELOG.md"))
            } | Select-Object -First 1
        }
        if ($hit) { return $hit.FullName }
    }
    return $cands[0].FullName
}

foreach ($t in $Targets) {
    switch ($t.ToLower()) {
        "tracked" {
            # Use ProcessStartInfo instead of native-command capture. In this host, native
            # stdout inside the script could be empty without an error; an empty scan must fail.
            $psi = New-Object System.Diagnostics.ProcessStartInfo
            $psi.FileName = "git"
            $psi.Arguments = "-c core.quotePath=false ls-files"
            $psi.WorkingDirectory = $RepoRoot
            $psi.UseShellExecute = $false
            $psi.CreateNoWindow = $true
            $psi.RedirectStandardOutput = $true
            $psi.RedirectStandardError = $true
            $proc = [System.Diagnostics.Process]::Start($psi)
            $outTask = $proc.StandardOutput.ReadToEndAsync()
            $errTask = $proc.StandardError.ReadToEndAsync()
            $proc.WaitForExit()
            $stdout = $outTask.Result
            $stderr = $errTask.Result
            if ($proc.ExitCode -ne 0) {
                Write-Output ("SECRET-SCAN=ERROR git ls-files failed: " + $stderr.Trim())
                exit 2
            }
            $files = @(($stdout -split '\r?\n') | Where-Object { $_ })
            $files = @($files | Where-Object { $_ -and $_ -notlike '"*' })
            foreach ($f in $files) {
                if ($f -like "*.dll" -or $f -like "*.png" -or $f -like "*.mp4" -or $f -like "*.apk") { continue }
                Test-File "git-tracked" (Join-Path $RepoRoot $f)
            }
        }
        "resources" {
            # Unity packs everything under Assets/Resources into the player build.
            $res = Join-Path $RepoRoot "Assets/Resources"
            if (Test-Path -LiteralPath $res) {
                Get-ChildItem -LiteralPath $res -Recurse -File | ForEach-Object {
                    Test-File "packed-into-APK" $_.FullName
                }
            }
            $ship = Resolve-NumberedDir "07"
            if ($ship) {
                Get-ChildItem -LiteralPath $ship -Recurse -File -ErrorAction SilentlyContinue |
                    ForEach-Object { Test-File "submission-package" $_.FullName }
            }
        }
        "apks" {
            $apks = @()
            $bld = Join-Path $RepoRoot "build"
            if (Test-Path -LiteralPath $bld) {
                $apks += Get-ChildItem -LiteralPath $bld -Recurse -Filter *.apk -ErrorAction SilentlyContinue
            }
            $ev = Resolve-NumberedDir "05"
            if ($ev) {
                $apks += Get-ChildItem -LiteralPath $ev -Recurse -Filter *.apk -ErrorAction SilentlyContinue |
                    Sort-Object LastWriteTime -Descending | Select-Object -First 2
            }
            $archiveErrors = @()
            foreach ($a in ($apks | Sort-Object FullName -Unique)) {
                try {
                    $zip = [System.IO.Compression.ZipFile]::OpenRead($a.FullName)
                    try {
                        foreach ($entry in $zip.Entries) {
                            if ($entry.Length -gt 300MB) { continue }
                            $script:scanned++
                            $entryPath = "apk:" + $a.Name + "!" + $entry.FullName
                            if ($entry.Name -ieq "ai_credentials.json") {
                                [void]$hits.Add([pscustomobject]@{ Scope = "apk:" + $a.Name; File = $entryPath; Line = 1; Key = "forbidden-credential-file" })
                                continue
                            }
                            $stream = $entry.Open()
                            $memory = New-Object System.IO.MemoryStream
                            try {
                                $stream.CopyTo($memory)
                                $bytes = $memory.ToArray()
                            } finally {
                                $stream.Dispose()
                                $memory.Dispose()
                            }
                            Test-Bytes ("apk:" + $a.Name) $entryPath $bytes
                        }
                    } finally {
                        $zip.Dispose()
                    }
                } catch {
                    $archiveErrors += ($a.FullName + ": " + $_.Exception.Message)
                }
            }
            if ($archiveErrors.Count -gt 0) {
                foreach ($message in $archiveErrors) { Write-Output ("SECRET-SCAN=ERROR apk read failed: " + $message) }
                exit 2
            }
        }
        "logs" {
            # Post-build logs and logcat dumps may carry the Gradle env dump; scan as shipped evidence.
            $ev = Resolve-NumberedDir "05"
            if ($ev) {
                Get-ChildItem -LiteralPath $ev -Recurse -File -ErrorAction SilentlyContinue |
                    Where-Object { $_.Extension -eq ".log" -or $_.Extension -eq ".txt" } |
                    ForEach-Object { Test-File "build-log" $_.FullName }
            }
            $repoLogs = Join-Path $RepoRoot "Logs"
            if (Test-Path -LiteralPath $repoLogs) {
                Get-ChildItem -LiteralPath $repoLogs -Recurse -File -ErrorAction SilentlyContinue |
                    Where-Object { $_.Extension -eq ".log" -or $_.Extension -eq ".txt" } |
                    ForEach-Object { Test-File "build-log" $_.FullName }
            }
        }
    }
}

Write-Output "SHOTFIELD SECRET SCAN"
Write-Output ("time=" + (Get-Date -Format "yyyy-MM-dd HH:mm:ss"))
Write-Output ("targets=" + ($planned -join ","))
Write-Output ("scannedFiles=" + $script:scanned)
Write-Output ("suppressedKnownMetadataFalsePositive=" + $script:suppressedMetadata)
Write-Output ("hitCount=" + $hits.Count)

if ($script:scanned -eq 0) {
    Write-Output "SECRET-SCAN=ERROR nothing was read; a PASS here would be false"
    exit 2
}

if ($hits.Count -eq 0) {
    Write-Output ("SECRET-SCAN=PASS (" + $script:scanned + " files read, no credential pattern)")
    exit 0
}

foreach ($g in ($hits | Group-Object Scope)) {
    Write-Output ("SCOPE=" + $g.Name + " count=" + $g.Count)
    $g.Group | Select-Object -First 10 | ForEach-Object {
        Write-Output ("  " + $_.File + ":" + $_.Line + "  " + $_.Key)
    }
}

$inGit = @($hits | Where-Object { $_.Scope -eq "git-tracked" })
$inArtifact = @($hits | Where-Object { $_.Scope -like "packed-into-APK*" -or $_.Scope -like "apk:*" -or $_.Scope -eq "submission-package" })

if ($inGit.Count -gt 0) {
    Write-Output "GRADE=P0-IN-GIT (public repo exposure: revoke the key and scrub history)"
} elseif ($inArtifact.Count -gt 0) {
    Write-Output "GRADE=P0-IN-BUILD-INPUT (git is clean but the next APK will carry the key; move config out of Assets/Resources or read it from persistentDataPath / environment variable only)"
} else {
    Write-Output "GRADE=P1-LOCAL-ONLY"
}
Write-Output "SECRET-SCAN=FAIL"
if ($Strict) { exit 1 } else { exit 0 }
