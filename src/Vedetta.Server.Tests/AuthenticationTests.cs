using System.Net;
using Microsoft.AspNetCore.Antiforgery;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

namespace Vedetta.Server.Tests;

public class AuthenticationTests : IClassFixture<VedettaWebFactory>
{
    private readonly VedettaWebFactory _factory;

    public AuthenticationTests(VedettaWebFactory factory)
    {
        _factory = factory;
        _factory.Setup.SetupRequired = false;
    }

    [Theory]
    [InlineData("/")]
    [InlineData("/admin/users")]
    [InlineData("/admin/audit")]
    [InlineData("/account/manage")]
    [InlineData("/admin/enrollment/install-script")]
    [InlineData("/admin/enrollment/agent-package")]
    public async Task Protected_pages_redirect_anonymous_users_to_login(string path)
    {
        using var client = _factory.CreateHttpsClient();

        using var response = await client.GetAsync(path);

        Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
        Assert.Contains("/account/login", response.Headers.Location!.OriginalString);
    }

    [Fact]
    public async Task Login_page_is_anonymous_and_in_italian()
    {
        using var client = _factory.CreateHttpsClient();

        using var response = await client.GetAsync("/account/login");
        var html = await response.Content.ReadAsStringAsync();

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Contains("lang=\"it\"", html);
        Assert.Contains("Nome utente", html);
    }

    [Fact]
    public async Task Login_redirects_to_setup_when_there_are_no_users()
    {
        _factory.Setup.SetupRequired = true;
        using var client = _factory.CreateHttpsClient();

        using var response = await client.GetAsync("/account/login");

        Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
        Assert.Contains("/setup", response.Headers.Location!.OriginalString);
    }

    [Fact]
    public async Task Setup_redirects_to_login_when_users_exist()
    {
        using var client = _factory.CreateHttpsClient();

        using var response = await client.GetAsync("/setup");

        Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
        Assert.Contains("/account/login", response.Headers.Location!.OriginalString);
    }

    [Fact]
    public async Task Logout_without_antiforgery_token_is_rejected()
    {
        using var client = _factory.CreateHttpsClient();

        using var response = await client.PostAsync("/account/logout", new FormUrlEncodedContent(new Dictionary<string, string>()));

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public void Authentication_and_antiforgery_cookies_are_secure()
    {
        var cookies = _factory.Services.GetRequiredService<IOptionsMonitor<CookieAuthenticationOptions>>();
        foreach (var scheme in new[] { IdentityConstants.ApplicationScheme, IdentityConstants.TwoFactorUserIdScheme })
        {
            var options = cookies.Get(scheme);
            Assert.True(options.Cookie.HttpOnly);
            Assert.Equal(CookieSecurePolicy.Always, options.Cookie.SecurePolicy);
            Assert.Equal(SameSiteMode.Strict, options.Cookie.SameSite);
        }

        var application = cookies.Get(IdentityConstants.ApplicationScheme);
        Assert.Equal("/account/login", application.LoginPath.Value);
        Assert.Equal(TimeSpan.FromHours(8), application.ExpireTimeSpan);

        var antiforgery = _factory.Services.GetRequiredService<IOptions<AntiforgeryOptions>>().Value;
        Assert.Equal(CookieSecurePolicy.Always, antiforgery.Cookie.SecurePolicy);
        Assert.Equal(SameSiteMode.Strict, antiforgery.Cookie.SameSite);
    }

    [Fact]
    public void Identity_enforces_password_and_lockout_rules()
    {
        var identity = _factory.Services.GetRequiredService<IOptions<IdentityOptions>>().Value;

        Assert.Equal(12, identity.Password.RequiredLength);
        Assert.Equal(5, identity.Lockout.MaxFailedAccessAttempts);
        Assert.Equal(TimeSpan.FromMinutes(15), identity.Lockout.DefaultLockoutTimeSpan);
    }
}
