using Microsoft.Playwright;

namespace MarketBlog.UiTests.Pages;

public sealed class StoryPage(IPage page)
{
    private readonly IPage _page = page;

    public ILocator Heading(string title) =>
        _page.GetByRole(AriaRole.Heading, new() { Name = title });

    public ILocator StoryText(string text) => _page.Locator(".prose").GetByText(text);
    public ILocator EditLink => _page.GetByRole(AriaRole.Link, new() { Name = "Edit story" });
    public ILocator DeleteButton => _page.GetByRole(AriaRole.Button, new() { Name = "Delete" });
}
