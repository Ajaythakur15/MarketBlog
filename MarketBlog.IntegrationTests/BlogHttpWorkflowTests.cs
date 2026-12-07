using System.Diagnostics;
using System.Net;
using System.Net.Sockets;
using System.Text.RegularExpressions;
using NUnit.Framework;

namespace MarketBlog.IntegrationTests;

[TestFixture]
[NonParallelizable]
public sealed class BlogHttpWorkflowTests
{
    private const string AdminPassword = "integration-test-password-2026";
    private Process? _app;
    private HttpClient _client = null!;
    private string _baseUrl = "";
    private string _dataDirectory = "";
    private string _appOutput = "";

    [SetUp]
    public async Task StartIsolatedApplication()
    {
        var root = FindRepositoryRoot();
        var configuration = new DirectoryInfo(AppContext.BaseDirectory).Parent?.Name ?? "Debug";
        var appDll = Path.Combine(root, "MarketBlog", "bin", configuration, "net10.0", "MarketBlog.dll");
        Assert.That(File.Exists(appDll), Is.True, $"Build the solution first. Missing app: {appDll}");

        _appOutput = "";
        await IntegrationDatabaseFixture.ResetPostsAsync();
        _baseUrl = $"http://127.0.0.1:{ReservePort()}";
        _dataDirectory = IntegrationDatabaseFixture.DataDirectory;
        var handler = new HttpClientHandler { AllowAutoRedirect = false, UseCookies = true };
        _client = new HttpClient(handler) { BaseAddress = new Uri(_baseUrl), Timeout = TimeSpan.FromSeconds(3) };

        var startInfo = new ProcessStartInfo("dotnet")
        {
            WorkingDirectory = Path.Combine(root, "MarketBlog"),
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true
        };
        startInfo.ArgumentList.Add(appDll);
        startInfo.ArgumentList.Add("--urls");
        startInfo.ArgumentList.Add(_baseUrl);
        startInfo.Environment["MARKETBLOG_ADMIN_PASSWORD"] = AdminPassword;
        startInfo.Environment["MARKETBLOG_DATA_DIRECTORY"] = _dataDirectory;
        startInfo.Environment["MARKETBLOG_DATABASE_PATH"] = IntegrationDatabaseFixture.DatabasePath;
        startInfo.Environment["MARKETBLOG_LEGACY_POSTS_PATH"] = Path.Combine(_dataDirectory, "no-legacy-posts.json");
        startInfo.Environment["MARKETBLOG_SKIP_DB_MIGRATIONS"] = "true";
        _app = new Process { StartInfo = startInfo, EnableRaisingEvents = true };
        _app.OutputDataReceived += (_, args) => { if (args.Data is not null) _appOutput += args.Data + Environment.NewLine; };
        _app.ErrorDataReceived += (_, args) => { if (args.Data is not null) _appOutput += args.Data + Environment.NewLine; };
        _app.Start();
        _app.BeginOutputReadLine();
        _app.BeginErrorReadLine();

        for (var attempt = 0; attempt < 40; attempt++)
        {
            if (_app.HasExited) Assert.Fail($"Application exited during startup. {_appOutput}");
            try
            {
                using var response = await _client.GetAsync("/health");
                if (response.StatusCode == HttpStatusCode.OK) return;
            }
            catch (HttpRequestException) { }
            catch (TaskCanceledException) { }
            await Task.Delay(150);
        }
        Assert.Fail($"Application did not become healthy at {_baseUrl}. {_appOutput}");
    }

    [TearDown]
    public void StopIsolatedApplication()
    {
        _client?.Dispose();
        if (_app is { HasExited: false }) _app.Kill(entireProcessTree: true);
        _app?.Dispose();
    }

    [Test]
    [Category("Integration")]
    public async Task HealthEndpoint_ReturnsOkStatus()
    {
        // Arrange
        // The isolated app is started in SetUp.

        // Act
        using var response = await _client.GetAsync("/health");
        var body = await response.Content.ReadAsStringAsync();

        // Assert
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        Assert.That(body, Does.Contain("\"status\":\"ok\""));
    }

    [Test]
    [Category("Integration")]
    public async Task GuestRequestingWriterPage_IsRedirectedToSignIn()
    {
        // Arrange
        // No authentication cookie exists in this fresh test client.

        // Act
        using var response = await _client.GetAsync("/write");

        // Assert
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.Redirect));
        Assert.That(response.Headers.Location?.AbsolutePath, Is.EqualTo("/admin/login"));
    }

    [Test]
    [Category("Integration")]
    public async Task InvalidPassword_IsRejectedWithoutCreatingWriterSession()
    {
        // Arrange
        var token = await GetAntiforgeryTokenAsync("/admin/login");

        // Act
        using var response = await _client.PostAsync("/admin/login", Form(
            ("__RequestVerificationToken", token), ("password", "not-the-configured-password")));

        // Assert
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.Unauthorized));
        var body = await response.Content.ReadAsStringAsync();
        Assert.That(body, Does.Contain("That password did not match"));
        using var writerPage = await _client.GetAsync("/write");
        Assert.That(writerPage.StatusCode, Is.EqualTo(HttpStatusCode.Redirect));
    }

    [Test]
    [Category("Integration")]
    public async Task PublishWorkflow_PersistsStoryAndServesItPublicly()
    {
        // Arrange
        await SignInAsync();
        var token = await GetAntiforgeryTokenAsync("/write");
        const string title = "Integration published story";
        const string body = "A saved story body.";

        // Act
        using var save = await _client.PostAsync("/save", Form(
            ("__RequestVerificationToken", token), ("title", title), ("author", "QA Writer"),
            ("category", "QA"), ("excerpt", "Integration preview"), ("content", body), ("publish", "true")));

        // Assert
        Assert.That(save.StatusCode, Is.EqualTo(HttpStatusCode.Redirect));
        var location = save.Headers.Location?.ToString();
        Assert.That(location, Does.StartWith("/p/"));
        using var story = await _client.GetAsync(location!);
        var page = await story.Content.ReadAsStringAsync();
        Assert.That(story.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        Assert.That(page, Does.Contain(title));
        Assert.That(page, Does.Contain(body));
        var savedPosts = await IntegrationDatabaseFixture.ReadPostsAsync();
        Assert.That(savedPosts.Any(post => post.Title == title && post.IsPublished), Is.True);
    }

    [Test]
    [Category("Integration")]
    public async Task DraftWorkflow_SavesPrivatelyAndReturnsNotFoundToGuest()
    {
        // Arrange
        await SignInAsync();
        var token = await GetAntiforgeryTokenAsync("/write");
        const string title = "Private integration draft";

        // Act
        using var save = await _client.PostAsync("/save", Form(
            ("__RequestVerificationToken", token), ("title", title), ("author", "QA Writer"),
            ("category", "QA"), ("excerpt", "Private preview"), ("content", "Private body"), ("publish", "false")));
        using var logoutPage = await _client.GetAsync("/");
        var logoutToken = ExtractToken(await logoutPage.Content.ReadAsStringAsync());
        using var logout = await _client.PostAsync("/admin/logout", Form(("__RequestVerificationToken", logoutToken)));
        using var listing = await _client.GetAsync("/");
        using var draft = await _client.GetAsync("/p/private-integration-draft");

        // Assert
        Assert.That(save.StatusCode, Is.EqualTo(HttpStatusCode.Redirect));
        Assert.That(logout.StatusCode, Is.EqualTo(HttpStatusCode.Redirect));
        Assert.That(await listing.Content.ReadAsStringAsync(), Does.Not.Contain(title));
        Assert.That(draft.StatusCode, Is.EqualTo(HttpStatusCode.NotFound));
    }

    [Test]
    [Category("Integration")]
    public async Task SaveWithoutValidAntiforgeryToken_IsRejected()
    {
        // Arrange
        await SignInAsync();

        // Act
        using var response = await _client.PostAsync("/save", Form(
            ("title", "CSRF probe"), ("author", "QA"), ("content", "Probe body"), ("publish", "true")));

        // Assert
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.BadRequest));
        Assert.That(await response.Content.ReadAsStringAsync(), Does.Contain("form expired"));
    }

    [Test]
    [Category("Integration")]
    public async Task MissingRequiredFields_AreRejectedAndNotPersisted()
    {
        // Arrange
        await SignInAsync();
        var token = await GetAntiforgeryTokenAsync("/write");

        // Act
        using var response = await _client.PostAsync("/save", Form(
            ("__RequestVerificationToken", token), ("title", ""), ("author", ""), ("content", ""), ("publish", "true")));
        var page = await response.Content.ReadAsStringAsync();

        // Assert
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.BadRequest));
        Assert.That(page, Does.Contain("Title is required."));
        Assert.That(page, Does.Contain("Author name is required."));
        Assert.That(page, Does.Contain("Story is required."));
        Assert.That(await IntegrationDatabaseFixture.ReadPostsAsync(), Is.Empty);
    }

    private async Task SignInAsync()
    {
        var token = await GetAntiforgeryTokenAsync("/admin/login");
        using var response = await _client.PostAsync("/admin/login", Form(
            ("__RequestVerificationToken", token), ("password", AdminPassword)));
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.Redirect));
    }

    private async Task<string> GetAntiforgeryTokenAsync(string path)
    {
        using var response = await _client.GetAsync(path);
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        return ExtractToken(await response.Content.ReadAsStringAsync());
    }

    private static string ExtractToken(string html)
    {
        var match = Regex.Match(html, "name=\"__RequestVerificationToken\" value=\"([^\"]+)\"");
        Assert.That(match.Success, Is.True, "The page should provide an antiforgery token.");
        return WebUtility.HtmlDecode(match.Groups[1].Value);
    }

    private static FormUrlEncodedContent Form(params (string Key, string Value)[] values) =>
        new(values.Select(value => new KeyValuePair<string, string>(value.Key, value.Value)));

    private static string FindRepositoryRoot()
    {
        for (var directory = new DirectoryInfo(AppContext.BaseDirectory); directory is not null; directory = directory.Parent)
            if (File.Exists(Path.Combine(directory.FullName, "MarketBlog", "MarketBlog.csproj"))) return directory.FullName;
        throw new DirectoryNotFoundException("Could not locate the MarketBlog solution root from the integration-test output directory.");
    }

    private static int ReservePort()
    {
        using var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        return ((IPEndPoint)listener.LocalEndpoint).Port;
    }
}
