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
        await Expect(Page.GetByText("No stories match that search.")).ToBeVisibleAsync();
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
}
