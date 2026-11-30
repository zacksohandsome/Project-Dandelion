#Requires -Version 7.0
param([string[]]$Path)

$ErrorActionPreference = 'Stop'
$root = (Resolve-Path -LiteralPath (Join-Path $PSScriptRoot '../..')).Path
$files = [System.Collections.Generic.HashSet[string]]::new([StringComparer]::OrdinalIgnoreCase)
if ($Path) {
    foreach ($entry in $Path) {
        $fullPath = [IO.Path]::GetFullPath($entry, $root)
        $relative = [IO.Path]::GetRelativePath($root, $fullPath).Replace('\', '/')
        if ($relative -notmatch '^Assets/(Scripts|Editor|Tests)/.+\.cs$' -or !(Test-Path -LiteralPath $fullPath -PathType Leaf)) {
            throw 'Pass existing C# files under Assets/Scripts, Assets/Editor, or Assets/Tests.'
        }
        $null = $files.Add($relative)
    }
} else {
    foreach ($folder in 'Assets/Scripts', 'Assets/Editor', 'Assets/Tests') {
        $directory = Join-Path $root $folder
        if (Test-Path -LiteralPath $directory -PathType Container) {
            Get-ChildItem -LiteralPath $directory -File -Filter '*.cs' -Recurse | ForEach-Object {
                $null = $files.Add([IO.Path]::GetRelativePath($root, $_.FullName).Replace('\', '/'))
            }
        }
    }
}
if (!$files.Count) {
    throw 'No project-owned C# files found.'
}

$covered = [System.Collections.Generic.HashSet[string]]::new([StringComparer]::OrdinalIgnoreCase)
$projects = foreach ($project in Get-ChildItem -LiteralPath $root -File -Filter '*.csproj') {
    [xml]$definition = Get-Content -LiteralPath $project.FullName -Raw
    $sources = @($definition.SelectNodes("//*[local-name()='Compile']/@Include") |
        ForEach-Object { $_.Value.Replace('\', '/') } | Where-Object { $files.Contains($_) })
    if (!$sources.Count) {
        continue
    }
    $unityAnalyzer = $definition.SelectNodes("//*[local-name()='Analyzer']/@Include") |
        Where-Object { (Split-Path -Leaf $_.Value) -eq 'Microsoft.Unity.Analyzers.dll' } |
        Select-Object -First 1
    if (!$unityAnalyzer -or !(Test-Path -LiteralPath ([IO.Path]::GetFullPath($unityAnalyzer.Value, $root)) -PathType Leaf)) {
        throw "Microsoft.Unity.Analyzers.dll is unavailable for $($project.Name). Regenerate Visual Studio project files from Unity."
    }
    $covered.UnionWith([string[]]$sources)
    [pscustomobject]@{ File = $project; Sources = $sources }
}
$missing = @($files | Where-Object { !$covered.Contains($_) })
if ($missing.Count) {
    throw ('Regenerate the Unity C# project files. Missing sources: ' + ($missing -join ', '))
}

$null = Get-Command dotnet -CommandType Application
$scratch = New-Item -ItemType Directory -Path (Join-Path ([IO.Path]::GetTempPath()) "FullBurstLint-$([guid]::NewGuid())")
$env:DOTNET_CLI_TELEMETRY_OPTOUT = '1'
$env:DOTNET_NOLOGO = '1'
$rules = 'IDE0005', 'UNT0006', 'UNT0007', 'UNT0008'
$violations = 0

Push-Location -LiteralPath $root
try {
    $targets = Join-Path $PSScriptRoot 'CSharpLint.targets'
    foreach ($selection in $projects) {
        $project = $selection.File
        $formatPaths = $selection.Sources
        $formatOutput = dotnet format whitespace $project.FullName --no-restore --verify-no-changes --include @formatPaths 2>&1
        $formatExit = $LASTEXITCODE
        $formatFindings = 0
        foreach ($line in $formatOutput) {
            if ([string]$line -match '^(.+\.cs)\((\d+),(\d+)\):\s*\w+\s+([A-Z]+)\b') {
                $file = [IO.Path]::GetRelativePath($root, [IO.Path]::GetFullPath($Matches[1], $root)).Replace('\', '/')
                if ($files.Contains($file)) {
                    Write-Output ('{0}({1},{2}): {3}' -f $file, $Matches[2], $Matches[3], $Matches[4])
                    $formatFindings++
                }
            }
        }
        if ($formatExit -ne 0 -and ($formatExit -ne 2 -or !$formatFindings)) {
            throw "dotnet format could not complete for $($project.Name) (exit $formatExit)."
        }
        $violations += $formatFindings

        $buildArguments = @(
            'msbuild', $project.FullName, '-nologo', '-v:quiet', '-t:Build',
            "-p:CustomAfterMicrosoftCommonTargets=$targets", "-p:FullBurstLintScratch=$($scratch.FullName)",
            "-p:OutputPath=$($scratch.FullName)/bin/", "-p:IntermediateOutputPath=$($scratch.FullName)/obj/",
            '-p:RunAnalyzers=true', '-p:UseSharedCompilation=false'
        )
        $buildOutput = dotnet @buildArguments 2>&1
        $buildExit = $LASTEXITCODE
        $buildCodes = @([regex]::Matches(($buildOutput -join [Environment]::NewLine), '\b(?:CS|MSB|NETSDK|AD)\d+\b').Value | Sort-Object -Unique)
        $analyzerFailures = @($buildCodes | Where-Object { $_ -match '^(AD\d+|CS803[234]|CS9057)$' })
        if ($buildExit -ne 0 -or $analyzerFailures.Count) {
            throw "C# analysis failed for $($project.Name) (exit $buildExit, diagnostics $($buildCodes -join ', '))."
        }

        $reportPath = Join-Path $scratch.FullName "$($project.BaseName).sarif"
        $report = Get-Content -LiteralPath $reportPath -Raw | ConvertFrom-Json
        foreach ($diagnostic in $report.runs.results) {
            if ($diagnostic.ruleId -notin $rules -or $diagnostic.suppressionStates) {
                continue
            }
            $location = $diagnostic.locations[0].resultFile
            $uri = [uri]$location.uri
            $localPath = if ($uri.IsAbsoluteUri) { $uri.LocalPath } else { [uri]::UnescapeDataString($location.uri) }
            $relative = [IO.Path]::GetRelativePath($root, [IO.Path]::GetFullPath($localPath, $root)).Replace('\', '/')
            if ($files.Contains($relative)) {
                Write-Output ('{0}({1},{2}): {3}' -f $relative, $location.region.startLine, $location.region.startColumn, $diagnostic.ruleId)
                $violations++
            }
        }
    }
    Write-Output "Checked $($files.Count) C# files. Lint findings: $violations."
} finally {
    Pop-Location
    $tempRoot = [IO.Path]::GetFullPath([IO.Path]::GetTempPath())
    $resolvedScratch = (Resolve-Path -LiteralPath $scratch.FullName).Path
    if ([IO.Path]::GetRelativePath($tempRoot, $resolvedScratch) -match '^FullBurstLint-[a-f0-9-]{36}$') {
        Remove-Item -LiteralPath $resolvedScratch -Recurse -Force
    }
}
exit [int]($violations -gt 0)
