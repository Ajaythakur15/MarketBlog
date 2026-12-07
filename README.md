# outputs

## QA CI/CD demo

### End-to-end flow

1. Push a code or test change to `master`.
2. CI restores and builds the .NET 8 solution.
3. Automated QA runs NUnit unit tests with coverage, plus the available HTTP integration and Playwright/Reqnroll browser tests.
4. CI publishes test results, coverage, and an application artifact.
5. A release can deploy the artifact to the self-hosted Windows agent on the developer PC for a local demonstration.

### Current demo status

- The latest Azure DevOps build shown, `MarketBlog build #20261201.2`, succeeded.
- The duplicate release definitions `New release pipeline (1)` and `New release pipeline (2)` are disabled.
- The remaining release targets the local agent. Production deployment is pending because no production server is available.
- GitHub Actions builds, tests, and packages the application; it does not deploy to GitHub Pages or production.

This setup demonstrates CI, automated QA, artifact publishing, and local-agent release without claiming a production deployment.
