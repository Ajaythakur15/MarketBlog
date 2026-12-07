param(
    [ValidateSet('Debug', 'Release')]
    [string] $Configuration = 'Release',
    [string] $ResultsDirectory
)

$ErrorActionPreference = 'Stop'
$repositoryRoot = (Resolve-Path (Join-Path $PSScriptRoot '..')).Path
$appDirectory = Join-Path $repositoryRoot 'MarketBlog'
$appDll = Join-Path $appDirectory "bin\$Configuration\net10.0\MarketBlog.dll"
$uiTestProject = Join-Path $repositoryRoot 'MarketBlog.UiTests\MarketBlog.UiTests.csproj'
$playwrightScript = Join-Path $repositoryRoot "MarketBlog.UiTests\bin\$Configuration\net10.0\playwright.ps1"
$baseUrl = if ($env:MARKETBLOG_UI_BASE_URL) { $env:MARKETBLOG_UI_BASE_URL } else { 'http://127.0.0.1:5089' }
$testTempRoot = if ($env:MARKETBLOG_UI_TEMP_ROOT) { $env:MARKETBLOG_UI_TEMP_ROOT } else { [IO.Path]::GetTempPath() }
$testDataDirectory = Join-Path $testTempRoot "MarketBlogUiTests\$([guid]::NewGuid().ToString('N'))"
$standardOutput = Join-Path $testDataDirectory 'app.stdout.log'
$standardError = Join-Path $testDataDirectory 'app.stderr.log'
$appProcess = $null
$previousAdminPassword = $env:MARKETBLOG_ADMIN_PASSWORD
$previousBaseUrl = $env:MARKETBLOG_UI_BASE_URL
$previousDataDirectory = $env:MARKETBLOG_DATA_DIRECTORY
$previousDatabasePath = $env:MARKETBLOG_DATABASE_PATH
$previousLegacyPostsPath = $env:MARKETBLOG_LEGACY_POSTS_PATH

if (!$ResultsDirectory) {
    $ResultsDirectory = Join-Path $repositoryRoot 'TestResults\UiTests'
}
New-Item -ItemType Directory -Force -Path $testDataDirectory, $ResultsDirectory | Out-Null

if (!(Test-Path -LiteralPath $appDll)) { throw "Build the solution first. Application DLL not found: $appDll" }
if (!(Test-Path -LiteralPath $playwrightScript)) { throw "Build the UI test project first. Playwright script not found: $playwrightScript" }

if ([string]::IsNullOrWhiteSpace($env:MARKETBLOG_ADMIN_PASSWORD)) {
    $env:MARKETBLOG_ADMIN_PASSWORD = [guid]::NewGuid().ToString('N') + 'Aa1!'
}
$env:MARKETBLOG_UI_BASE_URL = $baseUrl
$env:MARKETBLOG_DATA_DIRECTORY = $testDataDirectory
$env:MARKETBLOG_DATABASE_PATH = Join-Path $testDataDirectory 'marketblog.db'
$env:MARKETBLOG_LEGACY_POSTS_PATH = Join-Path $testDataDirectory 'no-legacy-posts.json'

try {
    Write-Host 'Installing the Playwright Chromium browser if needed...'
    & $playwrightScript install chromium
    if ($LASTEXITCODE -ne 0) { throw "Playwright browser installation failed with exit code $LASTEXITCODE" }

    $arguments = '"{0}" --urls {1}' -f $appDll, $baseUrl
    $appProcess = Start-Process -FilePath 'dotnet' -ArgumentList $arguments -WorkingDirectory $appDirectory -PassThru -WindowStyle Hidden -RedirectStandardOutput $standardOutput -RedirectStandardError $standardError

    $ready = $false
    for ($attempt = 0; $attempt -lt 60; $attempt++) {
        if ($appProcess.HasExited) {
            if (Test-Path -LiteralPath $standardError) { Get-Content -LiteralPath $standardError }
            throw "MarketBlog exited before becoming ready. Exit code: $($appProcess.ExitCode)"
        }

        try {
            $health = Invoke-RestMethod "$baseUrl/health" -TimeoutSec 2
            if ($health.status -eq 'ok') { $ready = $true; break }
        }
        catch { Start-Sleep -Seconds 1 }
    }

    if (!$ready) {
        if (Test-Path -LiteralPath $standardError) { Get-Content -LiteralPath $standardError }
        throw "MarketBlog did not become ready at $baseUrl."
    }

    Write-Host "Running Playwright UI tests against $baseUrl..."
    & dotnet test $uiTestProject --configuration $Configuration --no-build --no-restore --logger 'trx;LogFileName=ui-tests.trx' --results-directory $ResultsDirectory
    if ($LASTEXITCODE -ne 0) { throw "Playwright UI tests failed with exit code $LASTEXITCODE" }
}
finally {
    if ($null -ne $appProcess -and !$appProcess.HasExited) {
        Stop-Process -Id $appProcess.Id -Force
    }

    if ($null -eq $previousAdminPassword) { Remove-Item Env:MARKETBLOG_ADMIN_PASSWORD -ErrorAction SilentlyContinue }
    else { $env:MARKETBLOG_ADMIN_PASSWORD = $previousAdminPassword }
    if ($null -eq $previousBaseUrl) { Remove-Item Env:MARKETBLOG_UI_BASE_URL -ErrorAction SilentlyContinue }
    else { $env:MARKETBLOG_UI_BASE_URL = $previousBaseUrl }
    if ($null -eq $previousDataDirectory) { Remove-Item Env:MARKETBLOG_DATA_DIRECTORY -ErrorAction SilentlyContinue }
    else { $env:MARKETBLOG_DATA_DIRECTORY = $previousDataDirectory }
    if ($null -eq $previousDatabasePath) { Remove-Item Env:MARKETBLOG_DATABASE_PATH -ErrorAction SilentlyContinue }
    else { $env:MARKETBLOG_DATABASE_PATH = $previousDatabasePath }
    if ($null -eq $previousLegacyPostsPath) { Remove-Item Env:MARKETBLOG_LEGACY_POSTS_PATH -ErrorAction SilentlyContinue }
    else { $env:MARKETBLOG_LEGACY_POSTS_PATH = $previousLegacyPostsPath }
}
