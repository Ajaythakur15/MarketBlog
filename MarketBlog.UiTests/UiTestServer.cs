using System.Diagnostics;
using System.Net;
using System.Net.Sockets;
using System.Text;
using NUnit.Framework;

namespace MarketBlog.UiTests;

[SetUpFixture]
public sealed class UiTestServer
{
    private const string BaseUrlVariable = "MARKETBLOG_UI_BASE_URL";
    private const string PasswordVariable = "MARKETBLOG_ADMIN_PASSWORD";
    private const string DataDirectoryVariable = "MARKETBLOG_DATA_DIRECTORY";
    private const string DatabasePathVariable = "MARKETBLOG_DATABASE_PATH";
    private const string LegacyPostsPathVariable = "MARKETBLOG_LEGACY_POSTS_PATH";

    private readonly StringBuilder _output = new();
    private readonly object _outputLock = new();
    private Process? _appProcess;
    private string? _testDataDirectory;
    private string? _originalBaseUrl;
    private string? _originalAdminPassword;
    private string? _originalDataDirectory;
    private string? _originalDatabasePath;
    private string? _originalLegacyPostsPath;
    private bool _ownsApp;

    [OneTimeSetUp]
    public async Task StartIsolatedAppWhenNotProvidedByRunner()
    {
        _originalBaseUrl = Environment.GetEnvironmentVariable(BaseUrlVariable);
        _originalAdminPassword = Environment.GetEnvironmentVariable(PasswordVariable);
        _originalDataDirectory = Environment.GetEnvironmentVariable(DataDirectoryVariable);
        _originalDatabasePath = Environment.GetEnvironmentVariable(DatabasePathVariable);
        _originalLegacyPostsPath = Environment.GetEnvironmentVariable(LegacyPostsPathVariable);

        // Azure Pipelines and Run-UiTests.ps1 already start an isolated app and provide its credentials.
        if (!string.IsNullOrWhiteSpace(_originalBaseUrl) && !string.IsNullOrWhiteSpace(_originalAdminPassword))
        {
            if (!await IsHealthyAsync(_originalBaseUrl))
                throw new InvalidOperationException($"The configured UI test app is not responding at {_originalBaseUrl}.");
            return;
        }

        var root = FindRepositoryRoot();
        var configuration = new DirectoryInfo(AppContext.BaseDirectory).Parent?.Name ?? "Debug";
        var appDirectory = Path.Combine(root, "MarketBlog");
        var appDll = Path.Combine(appDirectory, "bin", configuration, "net10.0", "MarketBlog.dll");
        if (!File.Exists(appDll))
            throw new FileNotFoundException($"Build the solution before running browser tests. Application DLL not found: {appDll}");

        var port = ReserveLocalPort();
        var baseUrl = $"http://127.0.0.1:{port}";
        var password = Guid.NewGuid().ToString("N") + "Aa1!";
        var tempRoot = Environment.GetEnvironmentVariable("MARKETBLOG_UI_TEMP_ROOT");
        if (string.IsNullOrWhiteSpace(tempRoot)) tempRoot = Path.GetTempPath();
        _testDataDirectory = Path.Combine(tempRoot, "MarketBlogUiTests", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(_testDataDirectory);
        var databasePath = Path.Combine(_testDataDirectory, "marketblog.db");
        var legacyPostsPath = Path.Combine(_testDataDirectory, "no-legacy-posts.json");

        Environment.SetEnvironmentVariable(BaseUrlVariable, baseUrl);
        Environment.SetEnvironmentVariable(PasswordVariable, password);
        Environment.SetEnvironmentVariable(DataDirectoryVariable, _testDataDirectory);
        Environment.SetEnvironmentVariable(DatabasePathVariable, databasePath);
        Environment.SetEnvironmentVariable(LegacyPostsPathVariable, legacyPostsPath);

        var startInfo = new ProcessStartInfo("dotnet")
        {
            WorkingDirectory = appDirectory,
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true
        };
        startInfo.ArgumentList.Add(appDll);
        startInfo.ArgumentList.Add("--urls");
        startInfo.ArgumentList.Add(baseUrl);
        startInfo.Environment[PasswordVariable] = password;
        startInfo.Environment[DataDirectoryVariable] = _testDataDirectory;
        startInfo.Environment[DatabasePathVariable] = databasePath;
        startInfo.Environment[LegacyPostsPathVariable] = legacyPostsPath;

        _appProcess = new Process { StartInfo = startInfo, EnableRaisingEvents = true };
        _appProcess.OutputDataReceived += (_, eventArgs) => AppendOutput(eventArgs.Data);
        _appProcess.ErrorDataReceived += (_, eventArgs) => AppendOutput(eventArgs.Data);
        if (!_appProcess.Start())
            throw new InvalidOperationException("Could not start the isolated MarketBlog UI test app.");

        _ownsApp = true;
        _appProcess.BeginOutputReadLine();
        _appProcess.BeginErrorReadLine();

        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(30));
        while (!timeout.IsCancellationRequested)
        {
            if (_appProcess.HasExited)
                throw new InvalidOperationException($"The isolated MarketBlog app stopped unexpectedly.{Environment.NewLine}{ReadOutput()}");
            if (await IsHealthyAsync(baseUrl)) return;
            try { await Task.Delay(300, timeout.Token); }
            catch (OperationCanceledException) { break; }
        }

        throw new TimeoutException($"The isolated MarketBlog app did not become healthy at {baseUrl}.{Environment.NewLine}{ReadOutput()}");
    }

    [OneTimeTearDown]
    public async Task StopIsolatedAppAndRestoreEnvironment()
    {
        if (_ownsApp && _appProcess is { HasExited: false })
        {
            _appProcess.Kill(entireProcessTree: true);
            await _appProcess.WaitForExitAsync();
        }
        _appProcess?.Dispose();

        Environment.SetEnvironmentVariable(BaseUrlVariable, _originalBaseUrl);
        Environment.SetEnvironmentVariable(PasswordVariable, _originalAdminPassword);
        Environment.SetEnvironmentVariable(DataDirectoryVariable, _originalDataDirectory);
        Environment.SetEnvironmentVariable(DatabasePathVariable, _originalDatabasePath);
        Environment.SetEnvironmentVariable(LegacyPostsPathVariable, _originalLegacyPostsPath);

        if (_testDataDirectory is not null && Directory.Exists(_testDataDirectory))
        {
            try { Directory.Delete(_testDataDirectory, recursive: true); }
            catch (IOException) { /* Temporary test data can be removed by the OS later if a handle remains open. */ }
            catch (UnauthorizedAccessException) { /* Never fail test cleanup because a temporary file is still locked. */ }
        }
    }

    private static async Task<bool> IsHealthyAsync(string baseUrl)
    {
        try
        {
            using var client = new HttpClient { Timeout = TimeSpan.FromSeconds(1) };
            using var response = await client.GetAsync($"{baseUrl.TrimEnd('/')}/health");
            return response.StatusCode == HttpStatusCode.OK;
        }
        catch (HttpRequestException) { return false; }
        catch (TaskCanceledException) { return false; }
    }

    private static string FindRepositoryRoot()
    {
        for (var directory = new DirectoryInfo(AppContext.BaseDirectory); directory is not null; directory = directory.Parent)
        {
            if (File.Exists(Path.Combine(directory.FullName, "MarketBlog", "MarketBlog.csproj")))
                return directory.FullName;
        }
        throw new DirectoryNotFoundException("Could not locate the MarketBlog solution root from the UI test output directory.");
    }

    private static int ReserveLocalPort()
    {
        using var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        return ((IPEndPoint)listener.LocalEndpoint).Port;
    }

    private void AppendOutput(string? line)
    {
        if (line is null) return;
        lock (_outputLock) _output.AppendLine(line);
    }

    private string ReadOutput()
    {
        lock (_outputLock) return _output.ToString();
    }
}
