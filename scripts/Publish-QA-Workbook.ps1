[CmdletBinding()]
param(
    [Parameter(Mandatory = $true)]
    [string] $RepositoryRoot,

    [Parameter(Mandatory = $true)]
    [string] $WorkbookPath,

    [Parameter(Mandatory = $true)]
    [string] $GeneratedWorkbookPath,

    [string] $Branch = 'master'
)

$ErrorActionPreference = 'Stop'

function Invoke-Git {
    param([Parameter(Mandatory = $true)][string[]] $GitArguments)

    # Windows PowerShell reports native stderr as ErrorRecords. Git writes
    # ordinary progress/status messages there, so don't let the script-wide
    # Stop preference mistake those messages for a failed git command.
    $previousErrorActionPreference = $ErrorActionPreference
    try {
        $ErrorActionPreference = 'Continue'
        $output = & git -C $RepositoryRoot @GitArguments 2>&1
        $exitCode = $LASTEXITCODE
    }
    finally {
        $ErrorActionPreference = $previousErrorActionPreference
    }

    if ($output) { $output | ForEach-Object { Write-Host $_ } }
    if ($exitCode -ne 0) {
        throw "git $($GitArguments -join ' ') failed with exit code $exitCode."
    }
}

if (-not (Test-Path -LiteralPath $GeneratedWorkbookPath -PathType Leaf)) {
    Write-Warning "Generated QA workbook was not produced; skipping Git synchronization."
    exit 0
}

if ([string]::IsNullOrWhiteSpace($env:GITHUB_PUSH_TOKEN) -or $env:GITHUB_PUSH_TOKEN -match '^\$\(.+\)$') {
    Write-Warning 'GITHUB_PUSH_TOKEN is not configured. The QA artifact is available in the pipeline, but automatic Git pushes are skipped.'
    exit 0
}

if (-not (Test-Path -LiteralPath $WorkbookPath -PathType Leaf)) {
    throw "Tracked workbook not found: $WorkbookPath"
}

$sourceBranch = $env:BUILD_SOURCEBRANCH
if ($sourceBranch -and $sourceBranch -ne "refs/heads/$Branch") {
    Write-Host "Build source is '$sourceBranch'; automatic workbook commits are limited to refs/heads/$Branch. Skipping."
    exit 0
}

$oldConfigCount = $env:GIT_CONFIG_COUNT
$oldConfigKey0 = $env:GIT_CONFIG_KEY_0
$oldConfigValue0 = $env:GIT_CONFIG_VALUE_0
$oldConfigKey1 = $env:GIT_CONFIG_KEY_1
$oldConfigValue1 = $env:GIT_CONFIG_VALUE_1

try {
    $tokenBytes = [Text.Encoding]::UTF8.GetBytes("x-access-token:$($env:GITHUB_PUSH_TOKEN)")
    $authorization = [Convert]::ToBase64String($tokenBytes)
    $env:GIT_CONFIG_COUNT = '1'
    $env:GIT_CONFIG_KEY_0 = 'http.https://github.com/.extraheader'
    $env:GIT_CONFIG_VALUE_0 = "AUTHORIZATION: basic $authorization"

    Write-Host "Fetching GitHub $Branch to check for remote commits..."
    Invoke-Git @('fetch', '--no-tags', 'https://github.com/Ajaythakur15/MarketBlog.git', "+refs/heads/${Branch}:refs/remotes/marketblog-github/${Branch}")

    & git -C $RepositoryRoot merge-base --is-ancestor HEAD "refs/remotes/marketblog-github/$Branch"
    $currentIsBehind = $LASTEXITCODE -eq 0
    if ($LASTEXITCODE -gt 1) { throw 'Unable to compare the Azure and GitHub branch histories.' }

    if ($currentIsBehind) {
        Write-Host 'Fast-forwarding the build checkout to the newer GitHub commit.'
        Invoke-Git @('merge', '--ff-only', "refs/remotes/marketblog-github/$Branch")
    }
    else {
        & git -C $RepositoryRoot merge-base --is-ancestor "refs/remotes/marketblog-github/$Branch" HEAD
        $githubIsBehind = $LASTEXITCODE -eq 0
        if ($LASTEXITCODE -gt 1) { throw 'Unable to compare the Azure and GitHub branch histories.' }
        if (-not $githubIsBehind) {
            throw "Azure and GitHub '$Branch' histories have diverged. Reconcile the branches manually; this script will not force-push."
        }
    }

    Copy-Item -LiteralPath $GeneratedWorkbookPath -Destination $WorkbookPath -Force
    Invoke-Git @('add', '--', 'MarketBlog-Test-Cases.xlsx')

    & git -C $RepositoryRoot diff --cached --quiet -- MarketBlog-Test-Cases.xlsx
    if ($LASTEXITCODE -gt 1) { throw 'Unable to check for QA workbook changes.' }
    if ($LASTEXITCODE -eq 1) {
        Invoke-Git @('config', 'user.name', 'MarketBlog CI')
        Invoke-Git @('config', 'user.email', 'marketblog-ci@users.noreply.github.com')
        Invoke-Git @('commit', '-m', 'chore: update QA run summary [skip ci]')
    }
    else {
        Write-Host 'QA workbook has no changes; no report commit is needed.'
    }

    Write-Host "Pushing the QA workbook commit to Azure Repos ($Branch)..."
    Invoke-Git @('push', 'origin', "HEAD:refs/heads/$Branch")

    Write-Host "Pushing the QA workbook commit to GitHub ($Branch)..."
    Invoke-Git @('push', 'https://github.com/Ajaythakur15/MarketBlog.git', "HEAD:refs/heads/$Branch")
}
finally {
    $env:GIT_CONFIG_COUNT = $oldConfigCount
    $env:GIT_CONFIG_KEY_0 = $oldConfigKey0
    $env:GIT_CONFIG_VALUE_0 = $oldConfigValue0
    $env:GIT_CONFIG_KEY_1 = $oldConfigKey1
    $env:GIT_CONFIG_VALUE_1 = $oldConfigValue1
    $authorization = $null
    $tokenBytes = $null
}
