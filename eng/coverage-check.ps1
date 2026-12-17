#Requires -Version 7.0
<#
.SYNOPSIS
    Fails a build when line coverage of the changed code, or of the product, is below the repository's bar.

.DESCRIPTION
    SonarCloud's gate is 80% coverage on new code. This repository aims higher — 90% on what a change touches,
    and a product number that never goes backwards — and an aim that nothing measures is a wish. This script
    reads the Cobertura report the test run already produces (Microsoft.Testing.Platform's coverage
    extension, no VSTest collector) and checks both numbers without a token, a scanner or a network call, so
    it can run in the plain `ci.yml` job and on a laptop.

    "_Changed code_" is decided by git, not by the report: the `*.cs` files this branch touches under `src/`,
    minus tests, tooling and fixtures. A changed file that the report does not mention counts as 0% — that is
    the case that matters (new code no test reaches), and it is the one a lenient check would hide.

.PARAMETER Report
    Path to the Cobertura file. Defaults to the MTP extension's output under `TestResults/`.

.PARAMETER Baseline
    Git ref to diff against for "changed". Use `origin/main` in CI, `HEAD~1` on a laptop.

.PARAMETER ChangedThreshold
    Minimum line coverage for changed files, in percent. Default 90.

.PARAMETER ProductThreshold
    Minimum line coverage for the product, in percent. Default reads `eng/coverage-baseline.json`, so the
    floor rises only when someone raises it deliberately.

.PARAMETER SkipChanged
    Check the product number alone (used on a push to `main`, where the diff against itself is empty).

.NOTES
    Exit code 1 is a failing gate. The output lists every changed file with its rate, so a red run names the
    file to write a test for rather than leaving the author to guess.
#>
[CmdletBinding()]
param(
    [string] $Report = 'TestResults/sonar/coverage.cobertura.xml',
    [string] $Baseline = 'origin/main',
    [double] $ChangedThreshold = 90,
    [double] $ProductThreshold = -1,
    [switch] $SkipChanged
)

$ErrorActionPreference = 'Stop'

$root = Split-Path -Parent $PSScriptRoot
Push-Location $root

try {
    if (-not (Test-Path $Report)) {
        # `dotnet test` writes the report under the repository's TestResults; a direct `dotnet <tests>.dll`
        # run writes it next to the test binaries. Both are the same report, so look in the test output
        # instead of making a laptop user discover the difference through a stack trace.
        $fallback = Get-ChildItem -Path 'tests' -Recurse -Filter 'coverage.cobertura.xml' -ErrorAction SilentlyContinue |
            Sort-Object LastWriteTime -Descending |
            Select-Object -First 1
        if ($fallback) {
            Write-Host "using $($fallback.FullName) (no report at $Report)" -ForegroundColor Yellow
            $Report = $fallback.FullName
        }
        else {
            throw "No coverage report at $Report. Run: dotnet test --coverage --coverage-output-format cobertura"
        }
    }

    $baselineFile = 'eng/coverage-baseline.json'
    if (-not (Test-Path $baselineFile)) { throw "No $baselineFile; the floors live there." }

    if ($ProductThreshold -lt 0) {
        # Parenthesised member access on the pipeline rather than an intermediate variable: assigning an
        # `if` expression's output to a variable gave a hashtable-like object here, and reading a property off
        # it silently produced 0 — a floor of zero is a gate that passes everything.
        $ProductThreshold = [double](Get-Content $baselineFile -Raw | ConvertFrom-Json).productLinePercent
    }

    # Files a unit test cannot honestly measure, each with its reason in the file. The check prints that it
    # skipped them, so an exclusion is visible in every run rather than a silent hole.
    $exclusions = @((Get-Content $baselineFile -Raw | ConvertFrom-Json).exclusions)

    # A ratchet for files that predate the gate and sit below it: they may not fall below what they were, and
    # the number rises when the file is worked on. Without it, touching a 76 KB legacy class fails a rule the
    # change is not responsible for — and the honest response to that is a recorded floor, not a waived check.
    $fileFloors = @{}
    $floorObject = (Get-Content $baselineFile -Raw | ConvertFrom-Json).fileFloors
    if ($floorObject) {
        foreach ($property in $floorObject.PSObject.Properties) {
            $fileFloors[$property.Name] = [double] $property.Value
        }
    }

    [xml] $coverage = Get-Content $Report
    Write-Host ("report: {0} ({1:yyyy-MM-dd HH:mm})" -f $Report, (Get-Item $Report).LastWriteTime) -ForegroundColor DarkGray
    $files = @{}

    # Two packages are not product code and are excluded the same way SonarCloud excludes `eng/**`: the
    # evaluation runner (build tooling no test can execute) and the test MCP server (a fixture the suite
    # starts). Counting them would make the floor a number about tooling rather than about the product.
    $excluded = 'SharpCoreAgent.Evaluation', 'SharpCoreAgent.TestMcpServer'

    # Cobertura carries full paths; the last two segments are enough to key a repository file and survive a
    # different checkout directory on a runner.
    foreach ($package in $coverage.coverage.packages.package) {
        if ($excluded -contains $package.name) { continue }
        foreach ($class in $package.classes.class) {
            $path = [string] $class.filename
            $key = ($path -split '[\\/]')[-2..-1] -join '/'
            if (-not $files.ContainsKey($key)) { $files[$key] = @{ Valid = 0; Covered = 0 } }
            foreach ($line in $class.lines.line) {
                $files[$key].Valid++
                if ([int] $line.hits -gt 0) { $files[$key].Covered++ }
            }
        }
    }

    $productValid = 0
    $productCovered = 0
    foreach ($entry in $files.Values) {
        $productValid += $entry.Valid
        $productCovered += $entry.Covered
    }

    if ($productValid -eq 0) { throw "The report at $Report has no lines; Sonar would publish 0%." }
    $product = 100.0 * $productCovered / $productValid

    Write-Host ("product line coverage: {0:N2}% ({1}/{2} lines), floor {3:N1}%" -f $product, $productCovered, $productValid, $ProductThreshold)
    $productFailed = $product -lt $ProductThreshold

    $changedFailed = $false
    if (-not $SkipChanged) {
        # Two diffs, because a laptop checks before it commits: the branch's commits against the baseline,
        # plus whatever is still in the working tree. CI on a pull request has no working-tree changes, so
        # the second list is empty there and the first is the one that matters.
        $committed = & git diff --name-only "$Baseline...HEAD" -- '*.cs' 2>$null
        if ($LASTEXITCODE -ne 0) {
            throw "git diff against '$Baseline' failed. Fetch it first, or pass -SkipChanged."
        }

        $working = & git diff --name-only -- '*.cs' 2>$null

        # A new file is untracked, and `git diff` does not mention it — which is exactly the file most likely
        # to have no tests yet, so it has to be in the list.
        $untracked = & git ls-files --others --exclude-standard -- '*.cs' 2>$null

        # `@()` around each side is the actual fix, not a style choice: a git query with exactly one result
        # arrives as a single string, and `string + string` concatenates without a separator — which is how
        # three paths once became "ChatCommand.cssrc/...". Arrays add element-wise.
        $changed = @()
        foreach ($entry in @($committed) + @($working) + @($untracked)) {
            foreach ($path in ($entry -split "`r?`n")) {
                if ($path -and $path -like 'src/*' -and $path -notmatch '\.g\.cs$' -and $path -notmatch '\.Designer\.cs$') {
                    $changed += $path
                }
            }
        }

        $changed = @($changed | Sort-Object -Unique)

        if ($changed.Count -eq 0) {
            Write-Host "no source files changed since $Baseline; only the product floor applies" -ForegroundColor Yellow
        }
        else {
            Write-Host ''
            Write-Host "changed files (threshold $ChangedThreshold%, or the file's own floor):" -ForegroundColor Cyan
            foreach ($file in $changed) {
                $normalized = $file -replace '\\', '/'

                if ($exclusions -contains $normalized) {
                    Write-Host ("  skip   ---.--%  {0}  (excluded: see eng/coverage-baseline.json)" -f $file)
                    continue
                }

                $key = ($normalized -split '/' | Select-Object -Last 2) -join '/'
                $entry = $files[$key]
                $rate = if ($entry -and $entry.Valid -gt 0) { 100.0 * $entry.Covered / $entry.Valid } else { 0.0 }
                $floor = if ($fileFloors.ContainsKey($normalized)) { $fileFloors[$normalized] } else { $ChangedThreshold }
                $mark = if ($rate -lt $floor) { 'FAIL' } else { 'ok  ' }
                $note = if ($floor -ne $ChangedThreshold) { "  (legacy floor $floor%)" } else { '' }
                Write-Host ("  {0} {1,6:N1}%  {2}{3}" -f $mark, $rate, $file, $note)
                if ($rate -lt $floor) { $changedFailed = $true }
            }
        }
    }

    if ($productFailed -or $changedFailed) {
        Write-Host ''
        throw 'Coverage below the repository bar.'
    }

    Write-Host 'coverage gate passed' -ForegroundColor Green
}
finally {
    Pop-Location
}
