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
