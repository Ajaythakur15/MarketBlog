using Microsoft.Playwright;
using System.Text.RegularExpressions;

namespace MarketBlog.UiTests.Pages;

public sealed class StoryEditorPage(IPage page)
{
    private readonly IPage _page = page;

    public ILocator TitleInput => _page.Locator("#title");
    public ILocator AuthorInput => _page.Locator("#author");
    public ILocator TopicInput => _page.Locator("#category");
    public ILocator ExcerptInput => _page.Locator("#excerpt");
    public ILocator StoryInput => _page.Locator("#content");
    public ILocator ValidationSummary => _page.GetByRole(AriaRole.Alert);
    public ILocator FieldError(string field) => _page.Locator($"#{field}-error");

    public async Task FillAsync(string title, string author, string topic, string excerpt, string content)
    {
        await TitleInput.FillAsync(title);
        await AuthorInput.FillAsync(author);
        await TopicInput.FillAsync(topic);
        await ExcerptInput.FillAsync(excerpt);
        await StoryInput.FillAsync(content);
    }

    public Task SaveDraftAsync() =>
        _page.GetByRole(AriaRole.Button, new() { Name = "Save draft" }).ClickAsync();

    public Task PublishAsync() =>
        _page.GetByRole(AriaRole.Button, new() { NameRegex = new Regex("publish", RegexOptions.IgnoreCase) }).ClickAsync();

    public Task DeleteAsync() =>
        _page.GetByRole(AriaRole.Button, new() { Name = "Delete this story" }).ClickAsync();
}
