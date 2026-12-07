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

The helper installs Chromium if needed and runs the 22 Playwright/Reqnroll browser tests against isolated temporary app data. The same UI project can run in Visual Studio Test Explorer; its setup starts an isolated app automatically when test-runner environment variables are not supplied. Production data is not used.

## Test project boundaries

MarketBlog follows the separate-project pattern for learning and for keeping test runs explicit:

| Project | What it verifies | Infrastructure used |
| --- | --- | --- |
| `MarketBlog.Tests` | Fast unit tests for password verification and post-input validation | No database, network, or deployed service; these rules are pure code, so mocks are not needed |
| `MarketBlog.IntegrationTests` | HTTP routes, authentication, antiforgery, publish/draft behavior, and persistence | Starts the local app on a temporary loopback port and gives it a unique temporary JSON data directory per test |
| `MarketBlog.UiTests` | Browser journeys and acceptance scenarios | Starts an isolated local app and drives Chromium with Playwright/Reqnroll |

The integration tests are **not** tests against a deployed service or a real database. MarketBlog currently persists posts to `posts.json` through `IPostRepository`; `JsonPostRepository` is the current adapter. The integration suite exercises that real persistence code using disposable test data. It starts and stops the app for each test, so test records do not leak between runs. The unit-test project does not need a mocked database because the code it covers has no database dependency. When a database is introduced, add a database-backed `IPostRepository` adapter and configure it only for integration tests against a dedicated disposable test instance. Initialize the test database connection and apply migrations once per integration-test project/run, then reset or isolate mutable data for each test. Keep unit tests on fakes/mocks; never point tests at production data.

The Azure pipeline invokes each project separately and publishes each test result set separately. Read each run's passed, failed, and skipped counts independently: skipped/not-run tests are not passes. Only compare pass percentages using tests that actually executed (`Passed / (Passed + Failed)`); show skipped tests as a separate count.

For local runs, execute the same suites independently:

```powershell
dotnet test MarketBlog.Tests/MarketBlog.Tests.csproj --configuration Release
dotnet test MarketBlog.IntegrationTests/MarketBlog.IntegrationTests.csproj --configuration Release
.\scripts\Run-UiTests.ps1 -Configuration Release
```

## Manual and automated QA coverage

Use the layers together; TDD and BDD are practices, while unit, integration, browser, and manual testing are different coverage layers. `MarketBlog.Tests` contains fast NUnit checks using Arrange, Act, Assert. Use a red/green/refactor cycle when changing domain rules. `MarketBlog.IntegrationTests` starts an isolated local app and verifies important HTTP, authentication, antiforgery, persistence, draft privacy, and validation flows. `MarketBlog.UiTests` runs the Playwright Page Object Model suite and Reqnroll Given/When/Then acceptance scenarios for critical user journeys.

The `MarketBlog-Test-Cases.xlsx` workbook keeps one action per row under Test Case ID, Title, Step, Action, and Expected Result. Its automated results are recorded per test case from TRX files; the `Manual QA Checklist` sheet stays Not Run until a tester performs the check and records actual results and evidence. See `MANUAL-QA-CHECKLIST.md` for responsive layout, keyboard, screen-reader, browser, exploratory-input, and operational checks.

Run the integration suite locally with:

```powershell
dotnet test MarketBlog.IntegrationTests/MarketBlog.IntegrationTests.csproj --configuration Release
```
