# Ink & Idea

A single-writer blogging app built with C# and ASP.NET Core 10 LTS.

## Open and run

Install the .NET 10 SDK before building locally; `global.json` pins the solution to the supported .NET 10 SDK line. Azure Pipelines installs it through `UseDotNet@2`.

1. Open `MarketBlog.sln` in Visual Studio.
2. Set **MarketBlog** as the startup project.
3. Press **F5**. The app opens at `http://localhost:52775` over HTTP, so it does not need the ASP.NET Core HTTPS certificate.

Or run `dotnet run --project MarketBlog/MarketBlog.csproj` from this folder.

Posts are stored in SQLite at `MarketBlog/App_Data/marketblog.db` by default. ASP.NET antiforgery/authentication keys live under `MarketBlog/App_Data/keys`. Set `MARKETBLOG_DATA_DIRECTORY` to move the database and keys to a persistent data folder outside the application directory; set `MARKETBLOG_DATABASE_PATH` to override only the database file. On first startup, existing `App_Data/posts.json` content is imported once into SQLite while the original file is left intact. The generated database and keys are ignored by Git. The `/health` endpoint returns a small JSON status response for local or pipeline checks.

To run locally with writer access in PowerShell, set a password in the current terminal before starting the app:

```powershell
$env:MARKETBLOG_ADMIN_PASSWORD = Read-Host "Choose an admin password"
dotnet run --project .\MarketBlog\MarketBlog.csproj
```

Open `/admin/login` on the local site to sign in. The password is not stored in the repository.

## Write and publish

- Create, edit, save as draft, publish, and delete stories.
- Public readers see published stories only; drafts and author controls require writer sign-in.
- Share published stories using their public URLs and copy-link buttons.
- Required fields: title (120 characters), story (up to 50,000 characters), and author name (60 characters).
- Optional fields: topic (40 characters) and short intro (220 characters). A preview is generated from the story when the intro is blank.
- Server-side validation displays field-specific errors and keeps submitted values in the form.
- Saving a draft and deleting a story show an accessible confirmation on the story list.

## Build and test

From this folder:

```powershell
dotnet restore MarketBlog.sln -m:1
dotnet build MarketBlog.sln --configuration Release --no-restore -m:1
dotnet test MarketBlog.Tests/MarketBlog.Tests.csproj --configuration Release --no-build --settings coverage.runsettings --collect:"XPlat Code Coverage"
dotnet test MarketBlog.IntegrationTests/MarketBlog.IntegrationTests.csproj --configuration Release --no-build --no-restore
.\scripts\Run-UiTests.ps1 -Configuration Release
```

The NUnit unit tests use Arrange, Act, Assert sections. `MarketBlog.IntegrationTests` exercises the real SQLite adapter through HTTP; its assembly setup applies migrations once to a temporary database, then resets data for each test. Browser tests live in `MarketBlog.UiTests` and use Playwright with Page Object Model classes under `MarketBlog.UiTests/Pages`. Reqnroll Gherkin scenarios in `MarketBlog.UiTests/Features` exercise those page objects with Given/When/Then steps. The suite covers positive writer and reader flows, invalid sign-in and form submission, each field's maximum and over-limit boundary, draft privacy, duplicate slugs, delete cancellation, safe rendering of story markup, and search/topic-filter regressions. It can run in Visual Studio Test Explorer: it starts an isolated local app and database automatically when no test app is supplied. The `Run-UiTests.ps1` helper installs Chromium if needed, starts the app with isolated temporary storage, database, and admin password, runs the browser tests, and stops the app afterward. Use a red/green/refactor cycle for TDD: write a failing NUnit unit test or Gherkin acceptance scenario first, implement the smallest change, then refactor while keeping the full suite green. See [docs/TESTING.md](../docs/TESTING.md) for the workflow. Coverage settings are scoped to `MarketBlog.Core`, which contains the app's validation logic.

## CI/CD

Azure DevOps is configured in `azure-pipelines.yml`. It builds the solution, publishes NUnit results and coverage, and uploads a deployable artifact. See [docs/CI-CD.md](../docs/CI-CD.md) for Azure Repos setup and deployment notes. A GitHub Actions workflow is also included under `.github/workflows` if you mirror this repository to GitHub.

This starter is designed for a single writer. Admin sign-in protects writing, editing, drafts, and deletion. Before public production hosting, use HTTPS, persistent storage for the SQLite file and data-protection keys, and store the admin password in the hosting secret store. For a multi-instance deployment, use a managed server database instead of SQLite.

## QA CI/CD demo notes

The QA pipeline flow for the latest push is:

1. A push to `master` starts the Azure DevOps build pipeline.
2. CI restores and builds the .NET 10 solution, runs NUnit unit tests with coverage, runs SQLite-backed HTTP integration tests, and runs Playwright/Reqnroll browser tests.
3. CI publishes test results, coverage, and a deployable application artifact.
4. The release pipeline can deploy that artifact to the self-hosted Windows agent on the developer PC for a local deployment demonstration.

The latest build shown in Azure DevOps, `MarketBlog build #20261201.2`, succeeded. The duplicate release definitions `New release pipeline (1)` and `New release pipeline (2)` were disabled. The remaining local-agent release is a demonstration target; production deployment is not configured because a production server is not available. The GitHub Actions workflow builds, tests, and packages the application; it does not deploy to GitHub Pages or production.
