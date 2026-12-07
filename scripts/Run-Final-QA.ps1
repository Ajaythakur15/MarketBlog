[CmdletBinding()]
param(
    [ValidateSet('Debug', 'Release')]
    [string] $Configuration = 'Release',
    [string] $ResultsRoot,
    [string] $Target = 'Local isolated app at 127.0.0.1:5089'
)

$ErrorActionPreference = 'Stop'
$repositoryRoot = (Resolve-Path (Join-Path $PSScriptRoot '..')).Path
if ([string]::IsNullOrWhiteSpace($ResultsRoot)) {
    $ResultsRoot = Join-Path $repositoryRoot 'TestResults\QA'
}
$runId = '{0}-{1}' -f (Get-Date -Format 'yyyyMMdd-HHmmss'), ([guid]::NewGuid().ToString('N').Substring(0, 8))
$runDirectory = Join-Path $ResultsRoot $runId
$unitDirectory = Join-Path $runDirectory 'Unit'
$integrationDirectory = Join-Path $runDirectory 'Integration'
$uiDirectory = Join-Path $runDirectory 'Ui'
New-Item -ItemType Directory -Force -Path $unitDirectory, $integrationDirectory, $uiDirectory | Out-Null

$solution = Join-Path $repositoryRoot 'MarketBlog.sln'
Write-Host "Restoring MarketBlog solution..."
& dotnet restore $solution -m:1
if ($LASTEXITCODE -ne 0) { Write-Error "dotnet restore failed with exit code $LASTEXITCODE"; exit 1 }

Write-Host "Building MarketBlog solution ($Configuration)..."
& dotnet build $solution --configuration $Configuration --no-restore -m:1
if ($LASTEXITCODE -ne 0) { Write-Error "dotnet build failed with exit code $LASTEXITCODE"; exit 1 }

$testExitCodes = [System.Collections.Generic.List[int]]::new()

Write-Host 'Running NUnit unit tests...'
& dotnet test (Join-Path $repositoryRoot 'MarketBlog.Tests\MarketBlog.Tests.csproj') `
    --configuration $Configuration --no-build --no-restore `
    --settings (Join-Path $repositoryRoot 'coverage.runsettings') `
    --collect:'XPlat Code Coverage' `
    --logger 'trx;LogFileName=unit-tests.trx' `
    --results-directory $unitDirectory
$testExitCodes.Add($LASTEXITCODE)

Write-Host 'Running HTTP integration tests...'
& dotnet test (Join-Path $repositoryRoot 'MarketBlog.IntegrationTests\MarketBlog.IntegrationTests.csproj') `
    --configuration $Configuration --no-build --no-restore `
    --logger 'trx;LogFileName=integration-tests.trx' `
    --results-directory $integrationDirectory
$testExitCodes.Add($LASTEXITCODE)

Write-Host 'Running Playwright/Reqnroll UI tests...'
try {
    & (Join-Path $PSScriptRoot 'Run-UiTests.ps1') -Configuration $Configuration -ResultsDirectory $uiDirectory
    $testExitCodes.Add([int]$LASTEXITCODE)
}
catch {
    Write-Warning "The UI runner stopped: $($_.Exception.Message)"
    $testExitCodes.Add(1)
}

Write-Host 'Refreshing the Excel QA summary from the current run TRX files...'
& (Join-Path $PSScriptRoot 'Update-QA-Summary.ps1') `
    -WorkbookPath (Join-Path $repositoryRoot 'MarketBlog-Test-Cases.xlsx') `
    -ResultsDirectory $runDirectory `
    -Configuration $Configuration `
    -Target $Target `
    -AllowMissing
if (-not $?) { Write-Error 'The Excel QA summary could not be refreshed.'; exit 1 }

Write-Host "QA run results: $runDirectory"
if (@($testExitCodes | Where-Object { $_ -ne 0 }).Count -gt 0) {
    Write-Error 'One or more automated test suites failed. The workbook was updated with the available results.'
    exit 1
}
Write-Host 'All automated suites passed.'
