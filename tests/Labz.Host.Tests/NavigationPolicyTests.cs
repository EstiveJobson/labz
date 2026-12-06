namespace Labz.Host.Tests;

// FND-7 (CI part of the navigation lock): only the virtual host that serves the bundled build is allowed.
public class NavigationPolicyTests
{
    [Theory]
    [InlineData("https://labz.example/index.html")]
    [InlineData("https://labz.example/assets/index.js")]
    [InlineData("https://LABZ.example/index.html#x")]
    [InlineData("https://labz.example:443/index.html")]
    public void The_virtual_host_is_allowed(string uri)
    {
        Assert.True(NavigationPolicy.IsAllowed(uri));
    }

    [Theory]
    [InlineData("https://example.com/")]
    [InlineData("http://labz.example/index.html")]
    [InlineData("https://labz.example.evil.com/index.html")]
    [InlineData("https://evil.com/?labz.example")]
    [InlineData("https://labz.example:8443/index.html")]
    [InlineData("https://user@labz.example/index.html")]
    [InlineData("file:///C:/Windows/win.ini")]
    [InlineData("about:blank")]
    [InlineData("javascript:alert(1)")]
    [InlineData("data:text/html,hi")]
    [InlineData("/index.html")]
    [InlineData("")]
    [InlineData(null)]
    public void Anything_else_is_blocked(string? uri)
    {
        Assert.False(NavigationPolicy.IsAllowed(uri));
    }

    [Fact]
    public void The_start_page_is_allowed()
    {
        Assert.True(NavigationPolicy.IsAllowed(NavigationPolicy.StartUri));
    }
}
