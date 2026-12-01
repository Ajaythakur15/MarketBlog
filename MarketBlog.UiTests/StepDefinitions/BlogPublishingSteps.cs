using System.Text.RegularExpressions;
using MarketBlog.UiTests.Pages;
using Microsoft.Playwright;
using NUnit.Framework;
using Reqnroll;
using static Microsoft.Playwright.Assertions;

namespace MarketBlog.UiTests.StepDefinitions;

[Binding]
public sealed class BlogPublishingSteps(ScenarioContext scenarioContext)
{
    private const string ArticleBody = "A browser-driven BDD scenario verifies this published article.";
    private static string BaseUrl => Environment.GetEnvironmentVariable("MARKETBLOG_UI_BASE_URL")!;

    private IPlaywright? _playwright;
    private IBrowser? _browser;
    private IPage? _page;
    private HomePage Home => new(_page!);
    private LoginPage Login => new(_page!);
    private StoryEditorPage Editor => new(_page!);
    private StoryPage Story => new(_page!);
    private string Title => scenarioContext.Get<string>("story-title");

    [BeforeScenario]
    public async Task StartBrowser()
    {
        _playwright = await Playwright.CreateAsync();
        _browser = await _playwright.Chromium.LaunchAsync(new BrowserTypeLaunchOptions { Headless = true });
        _page = await _browser.NewPageAsync();
    }

    [AfterScenario]
    public async Task StopBrowser()
    {
        if (_browser is not null) await _browser.CloseAsync();
        _playwright?.Dispose();
    }

    [Given("I am signed in as a writer")]
    public async Task GivenIAmSignedInAsAWriter()
    {
        await Home.OpenAsync(BaseUrl);
        await Home.OpenWriterSignInAsync();
        var password = Environment.GetEnvironmentVariable("MARKETBLOG_ADMIN_PASSWORD");
        Assert.That(password, Is.Not.Null.And.Not.Empty, "The isolated UI test server must provide a writer password.");
        await Login.SignInAsync(password!);
        await Expect(Home.SignOutButton).ToBeVisibleAsync();
    }

    [Given("I am on the writer sign-in page")]
    public Task GivenIAmOnTheWriterSignInPage() => Login.OpenAsync(BaseUrl);

    [When("I publish a story titled {string}")]
    public async Task WhenIPublishAStory(string titlePrefix)
    {
        var title = $"{titlePrefix} {Guid.NewGuid():N}";
        scenarioContext.Set(title, "story-title");
        await Home.OpenNewStoryAsync();
        await Editor.FillAsync(title, "BDD Writer", "BDD", "A story published by a Gherkin scenario.", ArticleBody);
        await Editor.PublishAsync();
        scenarioContext.Set(new Uri(_page!.Url).AbsolutePath.Split('/').Last(), "story-slug");
    }

    [Then("the published story is readable")]
    public async Task ThenThePublishedStoryIsReadable()
    {
        await Expect(Story.Heading(Title)).ToBeVisibleAsync();
        await Expect(Story.StoryText(ArticleBody)).ToBeVisibleAsync();
    }

    [When("I sign out and search for my story")]
    public async Task WhenISignOutAndSearchForMyStory()
    {
        await Home.OpenAsync(BaseUrl);
        await Home.SignOutAsync();
        await Home.SearchAsync(Title.ToLowerInvariant());
    }

    [Then("I see my story without editing controls")]
    public async Task ThenISeeMyStoryWithoutEditingControls()
    {
        var card = Home.StoryCard(Title);
        await Expect(card).ToBeVisibleAsync();
        await Expect(card.GetByRole(AriaRole.Link, new() { Name = "Edit story" })).ToHaveCountAsync(0);
        await Expect(card.GetByRole(AriaRole.Button, new() { Name = "Delete" })).ToHaveCountAsync(0);
    }

    [When("I attempt to sign in with an invalid password")]
    public Task WhenIAttemptToSignInWithAnInvalidPassword() => Login.SignInAsync("not-the-writer-password");

    [Then("the sign-in page reports an incorrect password")]
    public async Task ThenTheSignInPageReportsAnIncorrectPassword()
    {
        await Expect(Login.ErrorAlert).ToContainTextAsync("That password did not match");
        await Expect(Login.SignInButton).ToBeVisibleAsync();
    }

    [When("I try to publish an empty story")]
    public async Task WhenITryToPublishAnEmptyStory()
    {
        await Home.OpenNewStoryAsync();
        var response = await _page!.RunAndWaitForResponseAsync(
            () => Editor.PublishAsync(),
            candidate => candidate.Url.EndsWith("/save", StringComparison.OrdinalIgnoreCase));
        scenarioContext.Set(response.Status, "save-status");
    }

    [Then("required story fields are reported")]
    public async Task ThenRequiredStoryFieldsAreReported()
    {
        Assert.That(scenarioContext.Get<int>("save-status"), Is.EqualTo(400));
        await Expect(Editor.ValidationSummary).ToContainTextAsync("please check");
        await Expect(Editor.FieldError("title")).ToContainTextAsync("Title is required");
        await Expect(Editor.FieldError("author")).ToContainTextAsync("Author name is required");
        await Expect(Editor.FieldError("content")).ToContainTextAsync("Story is required");
    }

    [When("I save a draft titled {string}")]
    public async Task WhenISaveADraft(string titlePrefix)
    {
        var title = $"{titlePrefix} {Guid.NewGuid():N}";
        scenarioContext.Set(title, "story-title");
        await Home.OpenNewStoryAsync();
        await Editor.FillAsync(title, "BDD Writer", "Private", "Only a preview for the writer.", "This draft is not public.");
        await Editor.SaveDraftAsync();
        await Expect(_page!.GetByRole(AriaRole.Status)).ToContainTextAsync("Draft saved");
        scenarioContext.Set(Slug(title), "story-slug");
    }

    [When("I sign out")]
    public async Task WhenISignOut()
    {
        await Home.OpenAsync(BaseUrl);
        await Home.SignOutAsync();
    }

    [Then("a visitor cannot open the draft")]
    public async Task ThenAVisitorCannotOpenTheDraft()
    {
        var response = await _page!.GotoAsync($"{BaseUrl.TrimEnd('/')}/p/{scenarioContext.Get<string>("story-slug")}");
        Assert.That(response?.Status, Is.EqualTo(404));
        await Home.OpenAsync(BaseUrl);
        await Expect(Home.StoryCard(Title)).ToHaveCountAsync(0);
    }

    [When("I search for a phrase with no matches")]
    public Task WhenISearchForAPhraseWithNoMatches() => Home.SearchAsync($"no-match-{Guid.NewGuid():N}");

    [Then("the no-matches message is shown")]
    public async Task ThenTheNoMatchesMessageIsShown()
    {
        await Expect(Home.NoMatchesMessage).ToBeVisibleAsync();
        await Expect(Home.StoryCard(Title)).ToBeHiddenAsync();
    }

    [When("I search again for my story")]
    public Task WhenISearchAgainForMyStory() => Home.SearchAsync(Title.ToLowerInvariant());

    [When("I publish stories in two topics")]
    public async Task WhenIPublishStoriesInTwoTopics()
    {
        var suffix = Guid.NewGuid().ToString("N")[..8];
        var firstTitle = $"BDD first topic {suffix}";
        var secondTitle = $"BDD second topic {suffix}";
        var firstTopic = $"First topic {suffix}";
        var secondTopic = $"Second topic {suffix}";
        await PublishStoryInTopicAsync(firstTitle, firstTopic);
        await PublishStoryInTopicAsync(secondTitle, secondTopic);
        scenarioContext.Set(firstTitle, "first-topic-title");
        scenarioContext.Set(secondTitle, "second-topic-title");
        scenarioContext.Set(firstTopic, "first-topic-name");
    }

    [When("I filter to the first topic")]
    public Task WhenIFilterToTheFirstTopic() =>
        Home.TopicFilter(scenarioContext.Get<string>("first-topic-name")).ClickAsync();

    [Then("only the first topic story is shown")]
    public async Task ThenOnlyTheFirstTopicStoryIsShown()
    {
        await Expect(Home.StoryCard(scenarioContext.Get<string>("first-topic-title"))).ToBeVisibleAsync();
        await Expect(Home.StoryCard(scenarioContext.Get<string>("second-topic-title"))).ToBeHiddenAsync();
    }

    [When("I reset topic filters")]
    public Task WhenIResetTopicFilters() => Home.TopicFilter("All topics").ClickAsync();

    [Then("both topic stories are shown")]
    public async Task ThenBothTopicStoriesAreShown()
    {
        await Expect(Home.StoryCard(scenarioContext.Get<string>("first-topic-title"))).ToBeVisibleAsync();
        await Expect(Home.StoryCard(scenarioContext.Get<string>("second-topic-title"))).ToBeVisibleAsync();
    }

    private async Task PublishStoryInTopicAsync(string title, string topic)
    {
        await Home.OpenNewStoryAsync();
        await Editor.FillAsync(title, "BDD Writer", topic, "A topic-filter acceptance story.", ArticleBody);
        await Editor.PublishAsync();
        await Expect(Story.Heading(title)).ToBeVisibleAsync();
    }

    private static string Slug(string text) =>
        Regex.Replace(text.ToLowerInvariant(), "[^a-z0-9]+", "-").Trim('-');
}
