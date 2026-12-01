# Ink & Idea

A single-writer blogging app built with C# and ASP.NET Core 8.

## Open and run

1. Open `MarketBlog.sln` in Visual Studio.
2. Set **MarketBlog** as the startup project.
3. Press **F5**. The app opens at `http://localhost:52775` over HTTP, so it does not need the ASP.NET Core HTTPS certificate.

Or run `dotnet run --project MarketBlog/MarketBlog.csproj` from this folder.

Posts and ASP.NET antiforgery/authentication keys are stored under `MarketBlog/App_Data`. Set `MARKETBLOG_DATA_DIRECTORY` to use a persistent data folder outside the application directory. Keep this folder private and persistent; the keys are ignored by Git. The `/health` endpoint returns a small JSON status response for local or pipeline checks.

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
.\scripts\Run-UiTests.ps1 -Configuration Release
```

The NUnit unit tests use Arrange, Act, Assert sections. Browser tests live in `MarketBlog.UiTests` and use Playwright with Page Object Model classes under `MarketBlog.UiTests/Pages`. Reqnroll Gherkin scenarios in `MarketBlog.UiTests/Features` exercise those page objects with Given/When/Then steps. The suite covers positive writer and reader flows, invalid sign-in and form submission, each field's maximum and over-limit boundary, draft privacy, duplicate slugs, delete cancellation, safe rendering of story markup, and search/topic-filter regressions. It can run in Visual Studio Test Explorer: it starts an isolated local app automatically when no test app is supplied. The `Run-UiTests.ps1` helper installs Chromium if needed, starts the app with isolated temporary storage and an isolated admin password, runs the browser tests, and stops the app afterward. Use a red/green/refactor cycle for TDD: write a failing NUnit unit test or Gherkin acceptance scenario first, implement the smallest change, then refactor while keeping the full suite green. See [docs/TESTING.md](../docs/TESTING.md) for the workflow. Coverage settings are scoped to `MarketBlog.Core`, which contains the app's validation logic.

## CI/CD

Azure DevOps is configured in `azure-pipelines.yml`. It builds the solution, publishes NUnit results and coverage, and uploads a deployable artifact. See [docs/CI-CD.md](../docs/CI-CD.md) for Azure Repos setup and deployment notes. A GitHub Actions workflow is also included under `.github/workflows` if you mirror this repository to GitHub.

This starter is designed for a single writer. Admin sign-in protects writing, editing, drafts, and deletion. Before public production hosting, use HTTPS, durable database storage such as SQLite or SQL Server, and store the admin password in the hosting secret store.
