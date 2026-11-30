using System.Text.RegularExpressions;
using MarketBlog.UiTests.Pages;
using Microsoft.Playwright;
using Microsoft.Playwright.NUnit;
using NUnit.Framework;

namespace MarketBlog.UiTests;

[TestFixture]
[NonParallelizable]
public sealed class BlogJourneyTests : PageTest
{
    private static string BaseUrl =>
        Environment.GetEnvironmentVariable("MARKETBLOG_UI_BASE_URL") ?? "http://127.0.0.1:5089";

    [Test]
    [Category("Positive")]
    [Category("Regression")]
    public async Task GuestIsSentToWriterSignInBeforeOpeningEditor()
    {
        // Arrange
        var loginPage = new LoginPage(Page);

        // Act
        await Page.GotoAsync($"{BaseUrl.TrimEnd('/')}/write");

        // Assert
        await Expect(loginPage.Heading).ToBeVisibleAsync();
        await Expect(loginPage.PasswordInput).ToBeVisibleAsync();
    }

    [Test]
    [Category("Positive")]
    [Category("Regression")]
    public async Task AdminCanSaveEditPublishSearchAndDeleteAStory()
    {
        // Arrange
        var adminPassword = Environment.GetEnvironmentVariable("MARKETBLOG_ADMIN_PASSWORD");
        Assert.That(adminPassword, Is.Not.Null.And.Not.Empty,
            "Set MARKETBLOG_ADMIN_PASSWORD for the app and UI test process.");
        var title = $"Playwright journey {Guid.NewGuid():N}";
        var editedTitle = $"{title} revised";
        const string author = "Playwright Author";
        const string topic = "Automation";
        const string excerpt = "A story created by the browser workflow test.";
        const string content = "This story verifies the complete author and reader journey.";
        var homePage = new HomePage(Page);
        var loginPage = new LoginPage(Page);
        var editorPage = new StoryEditorPage(Page);
        var storyPage = new StoryPage(Page);

        // Act: sign in, create a draft, and publish it.
        await homePage.OpenAsync(BaseUrl);
        await homePage.OpenWriterSignInAsync();
        await loginPage.SignInAsync(adminPassword!);
        await Expect(homePage.SignOutButton).ToBeVisibleAsync();
        await homePage.OpenNewStoryAsync();
        await editorPage.FillAsync(title, author, topic, excerpt, content);
        await editorPage.SaveDraftAsync();

        // Assert: the draft is saved and available to the signed-in writer.
        await Expect(Page.GetByRole(AriaRole.Status)).ToContainTextAsync("Draft saved");
        await homePage.OpenDraftAsync(title);
        await editorPage.TitleInput.FillAsync(editedTitle);
        await editorPage.PublishAsync();
        await Expect(storyPage.Heading(editedTitle)).ToBeVisibleAsync();
        await Expect(storyPage.StoryText(content)).ToBeVisibleAsync();

        // Act: edit the published story and publish the updated title.
        await homePage.OpenAsync(BaseUrl);
        await homePage.OpenPublishedStoryEditorAsync(editedTitle);
        await editorPage.TitleInput.FillAsync(title);
        await editorPage.PublishAsync();
        await Expect(storyPage.Heading(title)).ToBeVisibleAsync();

        // Assert: public readers can find and read the published story, but cannot see author controls.
        await homePage.SignOutAsync();
        var storyCard = homePage.StoryCard(title);
        await Expect(storyCard).ToBeVisibleAsync();
        await Expect(storyCard.GetByRole(AriaRole.Link, new() { Name = "Edit story" })).ToHaveCountAsync(0);
        await homePage.SearchAsync("no matching story text");
        await Expect(storyCard).ToBeHiddenAsync();
        await Expect(homePage.NoMatchesMessage).ToBeVisibleAsync();
        await homePage.SearchAsync(title);
        await Expect(storyCard).ToBeVisibleAsync();

        // Act: sign back in and delete the published story.
        await homePage.OpenWriterSignInAsync();
        await loginPage.SignInAsync(adminPassword!);
        await Expect(homePage.StoryCard(title)).ToBeVisibleAsync();
        Page.Dialog += async (_, dialog) => await dialog.AcceptAsync();
        await homePage.StoryCard(title).GetByRole(AriaRole.Button, new() { Name = "Delete" }).ClickAsync();

        // Assert: deletion is confirmed and the story disappears from the public list.
        await Expect(Page.GetByRole(AriaRole.Status)).ToContainTextAsync("Story deleted");
        await Expect(homePage.StoryCard(title)).ToHaveCountAsync(0);
    }

    [Test]
    [Category("Negative")]
    public async Task InvalidAdminPasswordShowsAnErrorAndKeepsWriterSignedOut()
    {
        // Arrange
        var loginPage = new LoginPage(Page);
        await loginPage.OpenAsync(BaseUrl);

        // Act
        var response = await Page.RunAndWaitForResponseAsync(
            () => loginPage.SignInAsync("definitely-not-the-admin-password"),
            response => response.Url.EndsWith("/admin/login", StringComparison.OrdinalIgnoreCase));

        // Assert
        Assert.That(response.Status, Is.EqualTo(401));
        await Expect(loginPage.ErrorAlert).ToContainTextAsync("That password did not match");
        await Expect(Page.GetByRole(AriaRole.Button, new() { Name = "Sign out" })).ToHaveCountAsync(0);
    }

    [Test]
    [Category("Negative")]
    public async Task PublishingWithMissingRequiredFieldsShowsFieldErrors()
    {
        // Arrange
        var (homePage, loginPage) = await SignInAsync();
        var editorPage = new StoryEditorPage(Page);
        await homePage.OpenNewStoryAsync();

        // Act
        var response = await Page.RunAndWaitForResponseAsync(
            () => editorPage.PublishAsync(),
            response => response.Url.EndsWith("/save", StringComparison.OrdinalIgnoreCase));

        // Assert
        Assert.That(response.Status, Is.EqualTo(400));
        await Expect(editorPage.ValidationSummary).ToContainTextAsync("please check");
        await Expect(editorPage.FieldError("title")).ToContainTextAsync("Title is required");
        await Expect(editorPage.FieldError("author")).ToContainTextAsync("Author name is required");
        await Expect(editorPage.FieldError("content")).ToContainTextAsync("Story is required");
    }

    [Test]
    [Category("EdgeCase")]
    [Category("Positive")]
    public async Task StoryAtMaximumAllowedFieldLengthsCanBePublished()
    {
        // Arrange
        var (homePage, _) = await SignInAsync();
        await homePage.OpenNewStoryAsync();
        var editorPage = new StoryEditorPage(Page);
        var title = new string('T', 120);
        var author = new string('A', 60);
        var topic = new string('C', 40);
        var excerpt = new string('E', 220);
        var content = new string('S', 50_000);

        // Act
        await editorPage.FillAsync(title, author, topic, excerpt, content);
        await editorPage.PublishAsync();

        // Assert
        await Expect(new StoryPage(Page).Heading(title)).ToBeVisibleAsync();
        await Expect(Page.Locator(".article-author")).ToContainTextAsync(author);
        await Expect(Page.Locator(".article-meta .tag")).ToContainTextAsync(topic);
        await Expect(Page.Locator(".article-excerpt")).ToContainTextAsync(excerpt);
    }

    [TestCase("title", 120, "Title must be 120 characters or fewer.")]
    [TestCase("author", 60, "Author name must be 60 characters or fewer.")]
    [TestCase("category", 40, "Topic must be 40 characters or fewer.")]
    [TestCase("excerpt", 220, "Short intro must be 220 characters or fewer.")]
    [TestCase("content", 50_000, "Story must be 50000 characters or fewer.")]
    [Category("Negative")]
    [Category("EdgeCase")]
    public async Task PublishingFieldOneCharacterOverLimitIsRejected(string field, int maximum, string expectedError)
    {
        // Arrange
        var (homePage, _) = await SignInAsync();
        await homePage.OpenNewStoryAsync();
        var editorPage = new StoryEditorPage(Page);
        await editorPage.FillAsync("Valid title", "Valid author", "Valid topic", "Valid excerpt", "Valid story body");
        var fieldInput = field switch
        {
            "title" => editorPage.TitleInput,
            "author" => editorPage.AuthorInput,
            "category" => editorPage.TopicInput,
            "excerpt" => editorPage.ExcerptInput,
            "content" => editorPage.StoryInput,
            _ => throw new ArgumentOutOfRangeException(nameof(field))
        };
        var oversizedValue = new string('X', maximum + 1);

        // Act: set a value beyond the browser maxlength to verify server-side validation too.
        await fieldInput.EvaluateAsync("(element, value) => { element.value = value; }", oversizedValue);
        var response = await Page.RunAndWaitForResponseAsync(
            () => editorPage.PublishAsync(),
            response => response.Url.EndsWith("/save", StringComparison.OrdinalIgnoreCase));

        // Assert
        Assert.That(response.Status, Is.EqualTo(400));
        await Expect(editorPage.ValidationSummary).ToContainTextAsync(expectedError);
    }

    [Test]
    [Category("EdgeCase")]
    [Category("Regression")]
    public async Task DuplicateStoryTitlesReceiveDistinctPublicSlugs()
    {
        // Arrange
        var (homePage, _) = await SignInAsync();
        var title = $"Duplicate title {Guid.NewGuid():N}";
        var firstSlug = await CreatePublishedStoryAsync(homePage, title, "First version");
        var secondSlug = await CreatePublishedStoryAsync(homePage, title, "Second version");

        // Act
        await Page.GotoAsync($"{BaseUrl.TrimEnd('/')}/p/{secondSlug}");

        // Assert
        Assert.That(firstSlug, Is.Not.EqualTo(secondSlug));
        Assert.That(secondSlug, Does.EndWith("-2"));
        await Expect(new StoryPage(Page).Heading(title)).ToBeVisibleAsync();
        await Expect(new StoryPage(Page).StoryText("Second version")).ToBeVisibleAsync();
    }

    [Test]
    [Category("Negative")]
    public async Task DraftIsNotVisibleOrReadableToAVisitor()
    {
        // Arrange
        var (homePage, _) = await SignInAsync();
        var title = $"Private draft {Guid.NewGuid():N}";
        await homePage.OpenNewStoryAsync();
        var editorPage = new StoryEditorPage(Page);
        await editorPage.FillAsync(title, "Draft Author", "Private", "Draft excerpt", "Draft body");

        // Act
        await editorPage.SaveDraftAsync();
        await homePage.SignOutAsync();
        var response = await Page.GotoAsync($"{BaseUrl.TrimEnd('/')}/p/{Slug(title)}");

        // Assert
        Assert.That(response?.Status, Is.EqualTo(404));
        await homePage.OpenAsync(BaseUrl);
        await Expect(homePage.StoryCard(title)).ToHaveCountAsync(0);
    }

    [Test]
    [Category("Regression")]
    public async Task SearchIsCaseInsensitiveAndClearingItRestoresStories()
    {
        // Arrange
        var (homePage, _) = await SignInAsync();
        var title = $"Case Search {Guid.NewGuid():N}";
        await CreatePublishedStoryAsync(homePage, title, "Unique searchable body");
        await homePage.SignOutAsync();
        var allStoriesCount = await homePage.StoryCount.InnerTextAsync();
        await homePage.SearchAsync(title.ToLowerInvariant());
        var card = homePage.StoryCard(title);
        await Expect(card).ToBeVisibleAsync();
        await Expect(homePage.StoryCount).ToHaveTextAsync("1");

        // Act
        await homePage.TopicFilter("Automation").ClickAsync();
        await Expect(card).ToBeVisibleAsync();
        await homePage.TopicFilter("All topics").ClickAsync();
        await homePage.SearchAsync(string.Empty);

        // Assert
        await Expect(card).ToBeVisibleAsync();
        await Expect(homePage.StoryCount).ToHaveTextAsync(allStoriesCount);
    }

    [Test]
    [Category("Regression")]
    public async Task TopicFilterHidesOtherTopicsAndAllTopicsRestoresThem()
    {
        // Arrange
        var (homePage, _) = await SignInAsync();
        var suffix = Guid.NewGuid().ToString("N");
        var alphaTitle = $"Alpha topic {suffix}";
        var betaTitle = $"Beta topic {suffix}";
        var alphaTopic = $"Alpha {suffix}";
        await CreatePublishedStoryAsync(homePage, alphaTitle, "Alpha topic story", alphaTopic);
        await CreatePublishedStoryAsync(homePage, betaTitle, "Beta topic story", $"Beta {suffix}");
        await homePage.SignOutAsync();
        var alphaCard = homePage.StoryCard(alphaTitle);
        var betaCard = homePage.StoryCard(betaTitle);

        // Act
        await homePage.TopicFilter(alphaTopic).ClickAsync();

        // Assert
        await Expect(alphaCard).ToBeVisibleAsync();
        await Expect(betaCard).ToBeHiddenAsync();

        // Act: reset the topic filter.
        await homePage.TopicFilter("All topics").ClickAsync();

        // Assert
        await Expect(alphaCard).ToBeVisibleAsync();
        await Expect(betaCard).ToBeVisibleAsync();
    }

    [Test]
    [Category("EdgeCase")]
    [Category("Regression")]
    public async Task StoryMarkupIsRenderedAsTextRatherThanExecutableHtml()
    {
        // Arrange
        var (homePage, _) = await SignInAsync();
        const string untrustedContent = "<script>window.marketBlogXss = true;</script>";
        var title = $"Markup safety {Guid.NewGuid():N}";
        await CreatePublishedStoryAsync(homePage, title, untrustedContent);

        // Act: load the published story as a reader.
        await Page.GotoAsync(Page.Url);

        // Assert
        await Expect(Page.Locator(".prose")).ToContainTextAsync(untrustedContent);
        await Expect(Page.Locator(".prose script")).ToHaveCountAsync(0);
        Assert.That(await Page.EvaluateAsync<bool>("() => window.marketBlogXss === true"), Is.False);
    }

    [Test]
    [Category("Negative")]
    public async Task CancellingDeleteConfirmationKeepsTheStory()
    {
        // Arrange
        var (homePage, _) = await SignInAsync();
        var title = $"Keep this story {Guid.NewGuid():N}";
        await CreatePublishedStoryAsync(homePage, title, "Story should remain after cancellation.");
        await homePage.OpenAsync(BaseUrl);
        var card = homePage.StoryCard(title);
        Page.Dialog += async (_, dialog) => await dialog.DismissAsync();

        // Act
        await card.GetByRole(AriaRole.Button, new() { Name = "Delete" }).ClickAsync();

        // Assert
        await Expect(card).ToBeVisibleAsync();
        await Expect(Page.GetByRole(AriaRole.Status)).ToHaveCountAsync(0);
    }

    private async Task<(HomePage HomePage, LoginPage LoginPage)> SignInAsync()
    {
        var password = Environment.GetEnvironmentVariable("MARKETBLOG_ADMIN_PASSWORD");
        Assert.That(password, Is.Not.Null.And.Not.Empty,
            "The isolated UI test app must provide MARKETBLOG_ADMIN_PASSWORD.");
        var homePage = new HomePage(Page);
        var loginPage = new LoginPage(Page);
        await homePage.OpenAsync(BaseUrl);
        await homePage.OpenWriterSignInAsync();
        await loginPage.SignInAsync(password!);
        await Expect(homePage.SignOutButton).ToBeVisibleAsync();
        return (homePage, loginPage);
    }

    private async Task<string> CreatePublishedStoryAsync(HomePage homePage, string title, string content, string topic = "Automation")
    {
        await homePage.OpenNewStoryAsync();
        var editorPage = new StoryEditorPage(Page);
        await editorPage.FillAsync(title, "Automation Author", topic, "Automated test story", content);
        await editorPage.PublishAsync();
        await Expect(new StoryPage(Page).Heading(title)).ToBeVisibleAsync();
        return new Uri(Page.Url).AbsolutePath.Split('/').Last();
    }

    private static string Slug(string text) =>
        Regex.Replace(text.ToLowerInvariant(), "[^a-z0-9]+", "-").Trim('-');
}
