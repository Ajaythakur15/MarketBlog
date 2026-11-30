using Microsoft.Playwright;

namespace MarketBlog.UiTests.Pages;

public sealed class HomePage(IPage page)
{
    private readonly IPage _page = page;

    private ILocator Navigation => _page.Locator(".top nav");
    public ILocator WriterSignInLink => Navigation.GetByRole(AriaRole.Link, new() { Name = "Writer sign in" });
    public ILocator WriteStoryLink => Navigation.GetByRole(AriaRole.Link, new() { Name = "Write a story" });
    public ILocator SignOutButton => _page.GetByRole(AriaRole.Button, new() { Name = "Sign out" });
    public ILocator SearchBox => _page.GetByRole(AriaRole.Searchbox, new() { Name = "Search stories" });
    public ILocator NoMatchesMessage => _page.GetByText("No stories match that search.");
    public ILocator StoryCount => _page.Locator(".story-count strong");
    public ILocator StoryCard(string title) => _page.Locator(".card").Filter(new() { HasText = title });
    public ILocator TopicFilter(string topic) => _page.GetByRole(AriaRole.Button, new() { Name = topic, Exact = true });

    public Task OpenAsync(string baseUrl) => _page.GotoAsync(baseUrl);
    public Task OpenWriterSignInAsync() => WriterSignInLink.ClickAsync();
    public Task OpenNewStoryAsync() => WriteStoryLink.ClickAsync();
    public Task SignOutAsync() => SignOutButton.ClickAsync();
    public Task SearchAsync(string text) => SearchBox.FillAsync(text);

    public Task OpenDraftAsync(string title) =>
        _page.Locator(".draft-list a").Filter(new() { HasText = title }).ClickAsync();

    public Task OpenPublishedStoryEditorAsync(string title) =>
        StoryCard(title).GetByRole(AriaRole.Link, new() { Name = "Edit story" }).ClickAsync();
}
