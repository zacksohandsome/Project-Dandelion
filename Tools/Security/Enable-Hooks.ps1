$ErrorActionPreference = 'Stop'
$root = (Resolve-Path -LiteralPath (Join-Path $PSScriptRoot '../..')).Path
$safeRoot = $root.Replace('\', '/')
$gitRoot = git -c "safe.directory=$safeRoot" -C $root rev-parse --show-toplevel
if ($LASTEXITCODE -ne 0 -or $gitRoot -ne $safeRoot) {
    throw 'Git root must match the project root.'
}

$gitVersion = git --version
if ($LASTEXITCODE -ne 0 -or $gitVersion -notmatch '^git version (\d+\.\d+\.\d+)' -or
    [version]$Matches[1] -lt [version]'2.36') {
    throw 'Git 2.36 or later is required.'
}
python -B -c 'import sys; sys.exit(sys.version_info < (3, 12))'
if ($LASTEXITCODE -ne 0) {
    throw 'Python 3.12 or later is required.'
}

$commonDir = git -c "safe.directory=$safeRoot" -C $root rev-parse --path-format=absolute --git-common-dir
if ($LASTEXITCODE -ne 0 -or -not $commonDir) {
    throw 'Cannot determine the Git common directory.'
}
$hookNames = @('pre-commit', 'commit-msg', 'pre-push', 'post-checkout', 'post-commit', 'post-merge')
$legacyDir = Join-Path $commonDir 'hooks'
if (Test-Path -LiteralPath $legacyDir) {
    $legacyDirItem = Get-Item -LiteralPath $legacyDir -Force
    if (-not $legacyDirItem.PSIsContainer -or $legacyDirItem.LinkType) {
        throw 'The default hooks directory requires manual review.'
    }
    $unsupported = Get-ChildItem -LiteralPath $legacyDir -Force | Where-Object {
        ($_.Name -cnotlike '*.sample' -and $_.Name -cnotin $hookNames) -or
        ($_.Name -cin $hookNames -and ($_.PSIsContainer -or $_.LinkType))
    }
    if ($unsupported) {
        throw 'The default hooks directory contains entries that require manual integration.'
    }
}

$effective = git -c "safe.directory=$safeRoot" -C $root config --get core.hooksPath
$configStatus = $LASTEXITCODE
if ($configStatus -ne 0 -and $configStatus -ne 1) {
    throw 'Cannot read the effective core.hooksPath.'
}
if ($configStatus -eq 0 -and $effective -cne '.githooks') {
    throw 'An existing core.hooksPath requires manual integration.'
}
$local = git -c "safe.directory=$safeRoot" -C $root config --local --get-all core.hooksPath
$localStatus = $LASTEXITCODE
if (($localStatus -ne 0 -and $localStatus -ne 1) -or
    ($localStatus -eq 0 -and ($configStatus -eq 1 -or @($local).Count -ne 1 -or $local -cne '.githooks'))) {
    throw 'The repository-local core.hooksPath requires manual integration.'
}

foreach ($name in @('check_secrets.py', 'run-hook.sh')) {
    if (-not (Test-Path -LiteralPath (Join-Path $PSScriptRoot $name) -PathType Leaf)) {
        throw 'A required security tool is missing.'
    }
}
foreach ($name in $hookNames) {
    $hookPath = Join-Path $root ".githooks/$name"
    if (-not (Test-Path -LiteralPath $hookPath -PathType Leaf)) {
        throw 'A required project hook is missing.'
    }
    if ($env:OS -ne 'Windows_NT') {
        chmod +x -- $hookPath
        if ($LASTEXITCODE -ne 0) {
            throw 'Cannot make a project hook executable.'
        }
    }
}

if ($localStatus -eq 1) {
    git -c "safe.directory=$safeRoot" -C $root config --local core.hooksPath .githooks
    if ($LASTEXITCODE -ne 0) {
        throw 'Cannot configure repository-local hooks.'
    }
}
$active = git -c "safe.directory=$safeRoot" -C $root config --get core.hooksPath
if ($LASTEXITCODE -ne 0 -or $active -cne '.githooks') {
    throw 'Project hooks are not effective.'
}
Write-Output 'Repository-local hooks are active in .githooks.'
