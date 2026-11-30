using Microsoft.Playwright;

namespace MarketBlog.UiTests.Pages;

public sealed class LoginPage(IPage page)
{
    private readonly IPage _page = page;

    public ILocator Heading => _page.GetByRole(AriaRole.Heading, new() { Name = "Welcome back." });
    public ILocator PasswordInput => _page.Locator("#password");
    public ILocator SignInButton => _page.GetByRole(AriaRole.Button, new() { Name = "Sign in" });
    public ILocator ErrorAlert => _page.GetByRole(AriaRole.Alert);

    public Task OpenAsync(string baseUrl) => _page.GotoAsync($"{baseUrl.TrimEnd('/')}/admin/login");

    public async Task SignInAsync(string password)
    {
        await PasswordInput.FillAsync(password);
        await SignInButton.ClickAsync();
    }
}
