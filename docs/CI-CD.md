# CI/CD setup for Azure DevOps

## What the pipeline does

`azure-pipelines.yml` runs on pushes to `main` or `master`. It installs the .NET 10 SDK, restores and builds the solution, runs NUnit unit tests, runs HTTP integration tests against an isolated temporary SQLite database, then runs the Playwright browser tests against another temporary local instance of MarketBlog with its own database. It publishes each test result set and Core coverage to the Azure Pipelines run, then creates a `MarketBlog` artifact with `dotnet publish` output. The pipeline targets the `Default` Windows self-hosted agent pool, since this organization currently has no Microsoft-hosted parallel jobs. The agent must be online for a run. The artifact is ready to deploy to an ASP.NET Core host.

The coverage runsettings scope the report to `MarketBlog.Core`, where the input validation logic lives. Test assemblies are excluded. The HTTP integration suite applies migrations once per run and verifies authentication, antiforgery, SQLite persistence, draft privacy, and validation. Browser tests use `Microsoft.Playwright.NUnit` and Page Object Model classes under `MarketBlog.UiTests/Pages`; Reqnroll Gherkin acceptance scenarios are under `MarketBlog.UiTests/Features`. The pipeline installs Chromium and uses isolated temporary databases, app data, and credentials; it does not touch production data.

## Connect it to Azure DevOps

1. Commit and push the contents of this folder (the folder containing `MarketBlog.sln`) to the Azure Repos repository root. Keep `.git` in place; do not commit build output folders.
2. In Azure DevOps, open **Pipelines → New pipeline**.
3. Choose **Azure Repos Git**, select your repository, then choose **Existing Azure Pipelines YAML file**.
4. Select branch `master` and `/azure-pipelines.yml`, review the YAML, and choose **Run**.
5. Approve the pipeline's access to the repository if Azure DevOps prompts you. Confirm your self-hosted agent is online in **Organization settings → Agent pools → Default → Agents**. If prompted, authorize the pipeline to use the `Default` pool. Pushes to `main` or `master` will then trigger the pipeline.
6. To validate pull requests into `master`, open **Repos → Branches**, choose `master`, open **Branch policies**, add **Build validation**, select this pipeline, set the trigger to **Automatic**, and mark the policy **Required**.

Azure Repos Git uses branch policies for PR validation; a YAML `pr:` block does not enable it. If your branch uses a name other than `main` or `master`, add it under `trigger.branches.include` in `azure-pipelines.yml`. For PR validation on that branch, also add a Build validation branch policy.

No deployment secret is required for build, test, coverage, or artifact publishing.

## Automatically publish the QA workbook to Git

After test execution, the pipeline refreshes `MarketBlog-Test-Cases.xlsx` from that run's TRX files and publishes the `MarketBlog-QA-Report` artifact. On `master`, it then fast-forwards to any newer GitHub commit when histories permit, copies in the generated workbook, and pushes the report commit to both Azure Repos and GitHub. The commit message contains `[skip ci]`, so the report update does not trigger a recursive build. The generated workbook is committed as a new follow-up commit; Azure build results themselves do not change an existing commit.

One-time setup:

1. In Azure DevOps, open **Pipelines → Library** (or **Pipelines → the pipeline → Edit → Variables**) and add a variable named `GITHUB_PUSH_TOKEN`. Mark it **Keep this value secret**. Use a GitHub fine-grained personal access token scoped only to `Ajaythakur15/MarketBlog`, with **Contents: Read and write**. Never put the token in YAML or commit it.
2. In **Project settings → Repositories → MarketBlog → Security**, grant the pipeline's project Build Service identity the **Contribute** permission on `master`. The script uses the Azure pipeline OAuth credential from checkout; it does not need a PAT for Azure Repos.
3. Confirm the pipeline is authorized to use the self-hosted `Default` agent pool and that the agent is online.
4. Run a build on `master`. Confirm the `Commit QA workbook to Azure Repos and GitHub` step succeeds, then check the new `[skip ci]` report commit on both remotes. Download `MarketBlog-QA-Report` from the run for the same workbook as an artifact.

The sync is deliberately limited to `master`; other branches and pull-request builds do not push. It will not force-push. If it finds diverged Azure and GitHub histories, it fails with a message so the branches can be reconciled safely. If `GITHUB_PUSH_TOKEN` is missing, build/test/artifact publication still work, and the sync step warns and skips.

## Run the same checks locally

From this folder, run:

```powershell
dotnet restore MarketBlog.sln -m:1
dotnet build MarketBlog.sln --configuration Release --no-restore -m:1
dotnet test MarketBlog.Tests/MarketBlog.Tests.csproj --configuration Release --no-build --settings coverage.runsettings --collect:"XPlat Code Coverage"
dotnet test MarketBlog.IntegrationTests/MarketBlog.IntegrationTests.csproj --configuration Release --no-build --no-restore
.\scripts\Run-UiTests.ps1 -Configuration Release
dotnet publish MarketBlog/MarketBlog.csproj --configuration Release --no-restore --output artifacts/MarketBlog
```

## Continuous deployment

The pipeline publishes a deployable build artifact but does not deploy it to a live site. Production deployment is intentionally pending: no production stage or hosting target has been configured. When you are ready, choose the hosting target (for example, Azure App Service), create an Azure Resource Manager service connection in Project Settings, then add a production deployment stage with an approval check. Store credentials in the service connection, not in the YAML file. Until then, successful runs only build, test, and publish the artifact.

This app stores posts in SQLite at `MARKETBLOG_DATABASE_PATH` (default: `App_Data/marketblog.db`) and ASP.NET authentication/antiforgery keys under `MARKETBLOG_DATA_DIRECTORY` (default: `App_Data`). Set both paths to private persistent storage before deploying to an environment where the app's file system is ephemeral; SQLite is appropriate for this single-writer demo, while a multi-instance production service should use a managed server database. Never commit the generated database or `keys` directory. The app exposes `/health` for a simple availability check. Writing, editing, and deleting require the admin password from `MARKETBLOG_ADMIN_PASSWORD`; configure it as a protected secret when you create a deployment, never as a committed YAML value.

## Framework support

The solution targets .NET 10 LTS and EF Core 10. Microsoft lists .NET 10 support through November 2028. See the [official .NET release support policy](https://learn.microsoft.com/en-us/dotnet/core/releases-and-support) and [EF Core release support](https://learn.microsoft.com/en-us/ef/core/what-is-new).
