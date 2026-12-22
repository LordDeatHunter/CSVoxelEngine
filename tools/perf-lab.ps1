<#
.SYNOPSIS
    Runs the perf-lab scenarios (OpenGLTest/visual-examples/perf-lab/*.json) one by one and prints one row per
    measured phase: frame ms, fps, CPU and GPU ms, chunks and the costliest profiler sections.

.DESCRIPTION
    Each scenario plays in its own test world (a void, a flat floor, a pool, a grove, a crowd; see "Test worlds" in
    docs/agents/dev-tools.md), so a row is one feature's cost instead of everything worldgen overlaps. A scenario's
    `mark` steps name the phases: the once-a-second `perf` lines (VOXEL_DEBUG=1) after a mark are averaged under
    its name, the first one dropped because its window straddles the mark. Build Release first.

.PARAMETER Scenario
    Scenario names (file names without .json) to run; all of them by default.

.PARAMETER Out
    Folder for the logs and results.csv; a fresh folder under the system temp by default.

.PARAMETER Time
    VOXEL_TIME for every run (147, a high morning sun, by default).

.PARAMETER Top
    How many of the costliest sections each row lists.

.PARAMETER Graphics
    Graphics variants to compare: each is a VOXEL_GRAPHICS value (a preset and/or option=value list, see
    "Test worlds and the perf lab" in docs/agents/dev-tools.md), 'saved' for the saved settings; separate them with ';' (a variant holds commas). Every
    scenario runs once per variant, the variants back to back, so a toggle's cost is read from adjacent runs.

.PARAMETER Repeat
    How many rounds of every scenario and variant to run (interleaved: round 1 of every variant, then round 2).
    The summary averages the rounds and shows the spread of the GPU column.

.EXAMPLE
    pwsh tools/perf-lab.ps1
    pwsh tools/perf-lab.ps1 -Scenario void,flat,water
    pwsh tools/perf-lab.ps1 -Scenario worldgen -Graphics 'high;high,shadows=off;high,waterreflections=off' -Repeat 3
#>
param(
    [string[]]$Scenario,
    [string]$Out,
    [double]$Time = 147,
    [int]$Top = 6,
    [int]$TimeoutSeconds = 300,
    [string[]]$Graphics = @(''),
    [int]$Repeat = 1
)

$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
$game = Join-Path $root 'OpenGLTest'
$exe = Join-Path $game 'bin/Release/net10.0/VoxelEngine.exe'
$labDir = Join-Path $game 'visual-examples/perf-lab'
if (-not (Test-Path $exe)) { throw "No Release build at $exe; run: dotnet build VoxelEngine.sln -c Release" }

# pwsh -File passes 'a,b' as one string
$Scenario = @($Scenario | ForEach-Object { $_ -split ',' } | Where-Object { $_ })
if (-not $Scenario) { $Scenario = Get-ChildItem $labDir -Filter *.json | ForEach-Object BaseName }
if (-not $Out) { $Out = Join-Path ([IO.Path]::GetTempPath()) ("perf-lab-" + (Get-Date -Format 'yyyyMMdd-HHmmss')) }
New-Item -ItemType Directory -Force $Out | Out-Null

# One `perf` console line (FrameProfiler.ConsoleLine) -> frame/cpu/gpu/chunks and every section's cpu and gpu avg
function ConvertFrom-PerfLine([string]$line) {
    if ($line -notmatch 'perf frame ([\d.]+)ms (\d+)fps cpu ([\d.]+) gpu (\S+) .*?chunks (\d+)/(\d+)') { return $null }
    $sample = [ordered]@{
        frame = [double]$Matches[1]; fps = [double]$Matches[2]; cpu = [double]$Matches[3]
        gpu = if ($Matches[4] -eq '--') { $null } else { [double]($Matches[4] -replace 'ms$', '') }
        chunks = [int]$Matches[5]; visible = [int]$Matches[6]; sections = @{}
    }
    $parts = $line -split ' \| '
    foreach ($part in $parts[1..($parts.Count - 1)]) {
        if ($part -match '^(\S+) ([\d.]+)~[\d.]+(?:/([\d.]+)~[\d.]+)?') {
            $sample.sections[$Matches[1]] = @{ cpu = [double]$Matches[2]; gpu = if ($Matches[3]) { [double]$Matches[3] } else { 0.0 } }
        }
    }
    return $sample
}

function Get-Mean($values) {
    $list = @($values | Where-Object { $null -ne $_ })
    if ($list.Count -eq 0) { return $null }
    return ($list | Measure-Object -Average).Average
}

# pwsh -File passes 'a','b' as one string too; a variant itself holds commas, so only ';' splits there
$Graphics = @($Graphics | ForEach-Object { $_ -split ';' } | ForEach-Object { if ($_ -eq 'saved') { '' } else { $_ } })
if (-not $Graphics) { $Graphics = @('') }

$rows = [System.Collections.Generic.List[object]]::new()
foreach ($round in 1..$Repeat) {
foreach ($name in $Scenario) {
foreach ($variant in $Graphics) {
    $script = Join-Path $labDir "$name.json"
    if (-not (Test-Path $script)) { Write-Warning "No scenario $script"; continue }
    $label = if ($variant) { $variant } else { 'saved' }
    $tag = ($label -replace '[^A-Za-z0-9=]+', '_') -replace '=', '-'
    $log = Join-Path $Out "$name.$tag.r$round.log"
    Write-Host "== $name [$label] round $round" -ForegroundColor Cyan

    $env:VOXEL_DEBUG = '1'
    $env:VOXEL_SCRIPT = $script
    $env:VOXEL_TIME = "$Time"
    if ($variant) { $env:VOXEL_GRAPHICS = $variant } else { Remove-Item Env:VOXEL_GRAPHICS -ErrorAction SilentlyContinue }
    try {
        $process = Start-Process -FilePath $exe -WorkingDirectory $game -RedirectStandardOutput $log `
            -RedirectStandardError "$log.err" -PassThru -NoNewWindow
        if (-not $process.WaitForExit($TimeoutSeconds * 1000)) {
            Write-Warning "$name still running after $TimeoutSeconds s; killing it"
            $process.Kill()
        }
    }
    finally {
        Remove-Item Env:VOXEL_DEBUG, Env:VOXEL_SCRIPT, Env:VOXEL_TIME, Env:VOXEL_GRAPHICS -ErrorAction SilentlyContinue
    }

    $samples = [ordered]@{}
    $mark = $null
    $skip = 0
    foreach ($line in Get-Content $log) {
        if ($line -match 'perf-mark (\S+)') { $mark = $Matches[1]; $skip = 1; $samples[$mark] = [System.Collections.Generic.List[object]]::new(); continue }
        if ($line -match "\[visual\] '.*' done") { $mark = $null; continue }
        if ($null -eq $mark -or $line -notmatch 'perf frame') { continue }
        if ($skip -gt 0) { $skip--; continue }
        $sample = ConvertFrom-PerfLine $line
        if ($sample) { $samples[$mark].Add($sample) }
    }
    if ($samples.Count -eq 0) { Write-Warning "$name logged no marked perf lines; see $log"; continue }

    foreach ($phase in $samples.Keys) {
        $list = $samples[$phase]
        if ($list.Count -eq 0) { Write-Warning "$name/$phase has no samples"; continue }
        $sectionNames = $list | ForEach-Object { $_.sections.Keys } | Sort-Object -Unique
        $sections = foreach ($section in $sectionNames) {
            [pscustomobject]@{
                name = $section
                cpu = Get-Mean ($list | ForEach-Object { $_.sections[$section].cpu })
                gpu = Get-Mean ($list | ForEach-Object { $_.sections[$section].gpu })
            }
        }
        $costliest = $sections | Sort-Object { [Math]::Max($_.cpu, $_.gpu) } -Descending | Select-Object -First $Top
        $rows.Add([pscustomobject]@{
            scenario = $name; phase = $phase; graphics = $label; round = $round; n = $list.Count
            frameMs = [Math]::Round((Get-Mean ($list | ForEach-Object frame)), 2)
            fps = [Math]::Round((Get-Mean ($list | ForEach-Object fps)), 0)
            cpuMs = [Math]::Round((Get-Mean ($list | ForEach-Object cpu)), 2)
            gpuMs = if ($null -ne ($g = Get-Mean ($list | ForEach-Object gpu))) { [Math]::Round($g, 2) } else { $null }
            chunks = [Math]::Round((Get-Mean ($list | ForEach-Object chunks)), 0)
            visible = [Math]::Round((Get-Mean ($list | ForEach-Object visible)), 0)
            top = ($costliest | ForEach-Object { '{0} {1:F2}/{2:F2}' -f $_.name, $_.cpu, $_.gpu }) -join ', '
            sections = $sections
        })
    }
}
}
}

$rows | Select-Object scenario, phase, graphics, round, n, frameMs, fps, cpuMs, gpuMs, chunks, visible, top | Format-Table -AutoSize -Wrap

if ($Repeat -gt 1 -or $Graphics.Count -gt 1) {
    # One row per scenario, phase and variant over the rounds: means, plus the GPU column's per-round range
    $summary = $rows | Group-Object scenario, phase, graphics | ForEach-Object {
        $group = $_.Group
        $gpus = @($group | ForEach-Object gpuMs | Where-Object { $null -ne $_ })
        [pscustomobject]@{
            scenario = $group[0].scenario; phase = $group[0].phase; graphics = $group[0].graphics; rounds = $group.Count
            frameMs = [Math]::Round((Get-Mean ($group | ForEach-Object frameMs)), 2)
            cpuMs = [Math]::Round((Get-Mean ($group | ForEach-Object cpuMs)), 2)
            gpuMs = if ($gpus) { [Math]::Round((Get-Mean $gpus), 2) } else { $null }
            gpuRange = if ($gpus) { '{0:F2}-{1:F2}' -f ($gpus | Measure-Object -Minimum).Minimum, ($gpus | Measure-Object -Maximum).Maximum } else { '' }
        }
    }
    Write-Host 'Summary over rounds' -ForegroundColor Cyan
    $summary | Format-Table -AutoSize
}

# Wide CSV: one column pair (cpu, gpu) per section, for diffing two runs
$allSections = $rows | ForEach-Object { $_.sections.name } | Sort-Object -Unique
$csv = foreach ($row in $rows) {
    $record = [ordered]@{
        scenario = $row.scenario; phase = $row.phase; graphics = $row.graphics; round = $row.round; n = $row.n; frameMs = $row.frameMs; fps = $row.fps
        cpuMs = $row.cpuMs; gpuMs = $row.gpuMs; chunks = $row.chunks; visible = $row.visible
    }
    foreach ($section in $allSections) {
        $entry = $row.sections | Where-Object name -eq $section
        $record["$section.cpu"] = if ($entry) { [Math]::Round($entry.cpu, 3) } else { $null }
        $record["$section.gpu"] = if ($entry) { [Math]::Round($entry.gpu, 3) } else { $null }
    }
    [pscustomobject]$record
}
$csv | Export-Csv (Join-Path $Out 'results.csv')
Write-Host "Logs and results.csv in $Out"
