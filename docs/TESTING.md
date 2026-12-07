# Testing with TDD, BDD, and Playwright

## TDD

Test-Driven Development is a development cycle, not a separate test framework:

1. Write one failing NUnit test for the behavior or rule you need.
2. Run it and confirm it fails for the intended reason (red).
3. Add the smallest implementation that makes it pass (green).
4. Refactor production code and tests while keeping the suite green.

Keep focused validation and domain logic in `MarketBlog.Tests`, with Arrange, Act, and Assert sections. Use Playwright UI tests when the behavior crosses browser pages, authentication, and persistence.

## BDD with Reqnroll and Playwright

Gherkin acceptance scenarios are in `MarketBlog.UiTests/Features`. Step definitions are in `MarketBlog.UiTests/StepDefinitions` and call the same Page Object Model classes as the NUnit browser tests. Scenarios use Given/When/Then so writers, developers, and testers can review the expected behavior together.

Current scenarios cover publishing and reader discovery, invalid writer credentials, draft privacy, required-field validation, empty-search recovery, and topic-filter reset. The existing NUnit UI suite adds positive, negative, boundary, and regression cases.

To add a scenario, write the expected behavior in a `.feature` file first, build to generate its NUnit test, then implement the missing steps using page objects. Run the scenario and the full UI suite after implementation. Install the Reqnroll for Visual Studio extension to get Gherkin editing and step navigation in Visual Studio.

## Run the suites

```powershell
dotnet restore MarketBlog.sln
dotnet build MarketBlog.sln --configuration Release
.\scripts\Run-UiTests.ps1 -Configuration Release
```

The helper installs Chromium if needed and runs the Playwright/Reqnroll browser tests against an isolated app and temporary SQLite database. The same UI project can run in Visual Studio Test Explorer; its setup starts an isolated app automatically when test-runner environment variables are not supplied. Production data is not used.

## Run all suites and refresh the Excel summary

Use the combined runner for a complete local QA pass:

```powershell
.\scripts\Run-Final-QA.ps1 -Configuration Release
```

It restores and builds the solution, runs unit, HTTP integration, and Playwright/Reqnroll browser tests into a new timestamped `TestResults/QA/<run-id>` folder, then updates `MarketBlog-Test-Cases.xlsx` from only those TRX files. The execution date comes from the latest TRX finish time; result statuses, durations, failures, totals, and pass rate are refreshed from the run. The pass-rate denominator is executed checks (`Passed + Failed`); skipped tests remain a separate count. Close the workbook in Excel before running so the file is not locked.

Running a suite directly from `dotnet test` or Visual Studio Test Explorer does not invoke the workbook updater. After running all suites manually, refresh the summary with:

```powershell
.\scripts\Update-QA-Summary.ps1 `
  -WorkbookPath .\MarketBlog-Test-Cases.xlsx `
  -UnitTrxPath .\TestResults\FinalQA\unit-tests.trx `
  -IntegrationTrxPath .\TestResults\FinalQA\Integration\integration-tests.trx `
  -UiTrxPath .\TestResults\FinalQA\Ui\ui-tests.trx `
  -Configuration Release
```

Azure Pipelines refreshes and publishes a copy as the `MarketBlog-QA-Report` artifact, then on `master` commits the generated workbook back to both Azure Repos and GitHub. The report commit uses `[skip ci]` so it does not start another build. Configure the Azure permissions and `GITHUB_PUSH_TOKEN` secret described in [CI/CD setup](CI-CD.md#automatically-publish-the-qa-workbook-to-git). If the secret is not configured, the artifact is still published and the pipeline logs a warning; it does not push. The workbook records the run that produced it, while its Git commit is a separate follow-up commit.

## Test project boundaries

MarketBlog follows the separate-project pattern for learning and for keeping test runs explicit:

| Project | What it verifies | Infrastructure used |
| --- | --- | --- |
| `MarketBlog.Tests` | Fast unit tests for password verification and post-input validation | No database, network, or deployed service; these rules are pure code, so mocks are not needed |
| `MarketBlog.IntegrationTests` | HTTP routes, authentication, antiforgery, publish/draft behavior, and persistence | Starts the local app on a temporary loopback port and uses a temporary SQLite database initialized once for the test project; post rows are cleared before each test |
| `MarketBlog.UiTests` | Browser journeys and acceptance scenarios | Starts an isolated local app with a temporary SQLite database and drives Chromium with Playwright/Reqnroll |

The integration suite exercises a real SQLite database through the app; it does not call a deployed service or production database. Its assembly setup creates one temporary database and applies EF Core migrations once per test run. Each test clears the `Posts` table before the app starts, and the app uses the same database file for that test. The UI suite uses a separate temporary database for every run. `MarketBlog.Tests` stays independent of persistence and tests pure validation/password rules, so it does not need artificial database mocks. If repository-consuming domain services are added later, give unit tests a fake `IPostRepository`. Never point tests at production data.

The app stores its default SQLite file at `MarketBlog/App_Data/marketblog.db`. `MARKETBLOG_DATABASE_PATH` can override the path; tests set it to a temporary location. EF Core applies checked-in migrations at app startup. On first startup, the app imports existing `App_Data/posts.json` once into SQLite, records that import in the database, and leaves the original JSON file untouched.

The Azure pipeline invokes each project separately and publishes each test result set separately. Read each run's passed, failed, and skipped counts independently: skipped/not-run tests are not passes. Only compare pass percentages using tests that actually executed (`Passed / (Passed + Failed)`); show skipped tests as a separate count.

For local runs, execute the same suites independently:

```powershell
dotnet test MarketBlog.Tests/MarketBlog.Tests.csproj --configuration Release
dotnet test MarketBlog.IntegrationTests/MarketBlog.IntegrationTests.csproj --configuration Release
.\scripts\Run-UiTests.ps1 -Configuration Release
```

Create a schema migration after changing the database model:

```powershell
dotnet tool restore
dotnet ef migrations add DescriptiveMigrationName --project MarketBlog/MarketBlog.csproj --startup-project MarketBlog/MarketBlog.csproj --output-dir Migrations
```

## Manual and automated QA coverage

Use the layers together; TDD and BDD are practices, while unit, integration, browser, and manual testing are different coverage layers. `MarketBlog.Tests` contains fast NUnit checks using Arrange, Act, Assert. Use a red/green/refactor cycle when changing domain rules. `MarketBlog.IntegrationTests` starts an isolated local app and verifies important HTTP, authentication, antiforgery, persistence, draft privacy, and validation flows. `MarketBlog.UiTests` runs the Playwright Page Object Model suite and Reqnroll Given/When/Then acceptance scenarios for critical user journeys.

The `MarketBlog-Test-Cases.xlsx` workbook keeps one action per row under Test Case ID, Title, Step, Action, and Expected Result. Its automated results are recorded per test case from TRX files; the `Manual QA Checklist` sheet stays Not Run until a tester performs the check and records actual results and evidence. See `MANUAL-QA-CHECKLIST.md` for responsive layout, keyboard, screen-reader, browser, exploratory-input, and operational checks.

Run the integration suite locally with:

```powershell
dotnet test MarketBlog.IntegrationTests/MarketBlog.IntegrationTests.csproj --configuration Release
```
