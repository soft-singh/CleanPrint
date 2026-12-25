# Pulls the latest commit of the current branch (normally main) from GitHub, deletes obsolete files (DeleteObsoleteFiles.ps1), then builds it with Publish.ps1
# (into ..\Publish). Needs Git for Windows on the PATH. Stops before building if the pull fails - e.g. local
# changes that clash with the incoming ones, or no network - so you never build a half-updated tree.
$ErrorActionPreference = "Stop"

function Wait-ForKeyPress {
    Write-Host ""
    Write-Host "Press any key to exit ..." -NoNewline
    try { $null = $Host.UI.RawUI.ReadKey("NoEcho,IncludeKeyDown") }
    catch { try { $null = Read-Host } catch { } }
    Write-Host ""
}

$root = Split-Path $PSScriptRoot -Parent

try {
    if (-not (Get-Command git -ErrorAction SilentlyContinue)) {
        throw "Git was not found. Install Git for Windows (https://git-scm.com) and run this again."
    }

    Set-Location $root
    $branch = (git rev-parse --abbrev-ref HEAD).Trim()
    if ($LASTEXITCODE -ne 0) { throw "Not a git repository: $root" }

    $before = (git rev-parse --short HEAD).Trim()
    Write-Host "Project root: $root"
    Write-Host "Pulling the latest '$branch' from GitHub (current commit $before)..."
    Write-Host ""

    git pull --ff-only --tags origin $branch
    if ($LASTEXITCODE -ne 0) {
        throw "git pull failed (see above). Nothing was built. If you have local changes, commit or discard them first."
    }

    $after = (git rev-parse --short HEAD).Trim()
    Write-Host ""
    if ($after -eq $before) { Write-Host "Already up to date ($after)." }
    else {
        Write-Host "Updated ${before} -> ${after}:"
        git --no-pager log --oneline "$before..$after"
    }
    Write-Host ""
}
catch {
    Write-Host ""
    Write-Host "=========================================" -ForegroundColor Red
    Write-Host "Pull FAILED." -ForegroundColor Red
    Write-Host $_.Exception.Message -ForegroundColor Red
    Write-Host "=========================================" -ForegroundColor Red
    Wait-ForKeyPress
    exit 1
}

# Tag the pulled commit ver_<Version> (the <Version> in Sources\CleanPrint.App\CleanPrint.App.csproj) and push the tag, unless that tag already exists
# on GitHub. Done here, on your PC with your own Git login, because the Claude Code session that makes the commits cannot push
# tags. Only after a successful build. A failure here is reported but never stops the build result from counting.
function Push-VersionTag {
    # Continue, not Stop: Windows PowerShell turns a native command's redirected stderr into errors, which Stop would throw.
    $ErrorActionPreference = "Continue"
    try {
        $csproj = Join-Path $root "Sources\CleanPrint.App\CleanPrint.App.csproj"
        $m = Select-String -Path $csproj -Pattern '<Version>([^<]+)</Version>' | Select-Object -First 1
        if (-not $m) { Write-Host "No <Version> in $csproj - not tagged." -ForegroundColor Yellow; return }
        $tag = "ver_" + $m.Matches[0].Groups[1].Value.Trim()

        git ls-remote --exit-code --tags origin "refs/tags/$tag" *> $null
        if ($LASTEXITCODE -eq 0) { Write-Host "Tag $tag is already on GitHub."; return }

        git rev-parse -q --verify "refs/tags/$tag" *> $null
        if ($LASTEXITCODE -ne 0) {
            git tag -a $tag -m $tag HEAD
            if ($LASTEXITCODE -ne 0) { throw "git tag failed." }
        }
        git push origin $tag
        if ($LASTEXITCODE -ne 0) { throw "git push of $tag failed." }
        Write-Host "Tagged $after as $tag and pushed the tag." -ForegroundColor Green
    }
    catch {
        Write-Host "Tagging skipped: $($_.Exception.Message)" -ForegroundColor Yellow
    }
}

# Delete files and folders that earlier versions removed (the pulled DeleteObsoleteFiles.ps1, so its list is the latest), before building.
# Git already removes tracked files it deletes; this clears what it leaves behind (e.g. old bin/obj after a folder move). A failure is reported and the build goes on.
Write-Host "Deleting obsolete files..."
powershell.exe -NoProfile -ExecutionPolicy Bypass -File (Join-Path $PSScriptRoot "DeleteObsoleteFiles.ps1")
if ($LASTEXITCODE -ne 0) { Write-Host "Deleting obsolete files failed (see above) - building anyway." -ForegroundColor Yellow }
Write-Host ""

# Build with the Publish.ps1 that was just pulled, in its own process, without its own key prompt (this script waits once, at the end).
powershell.exe -NoProfile -ExecutionPolicy Bypass -File (Join-Path $PSScriptRoot "Publish.ps1") -NoWait
$publishExit = $LASTEXITCODE
if ($publishExit -eq 0) {
    Write-Host ""
    Push-VersionTag
}
Wait-ForKeyPress
exit $publishExit
