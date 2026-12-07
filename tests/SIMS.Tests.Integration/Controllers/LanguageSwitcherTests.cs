// SIMS.Tests.Integration/Controllers/LanguageSwitcherTests.cs
// Verifies the top-left globe language switcher (EN / VI) on Login, Register, and authenticated workspaces + open-redirect protection.

using System.Net;
using FluentAssertions;
using Microsoft.AspNetCore.Mvc.Testing;
using SIMS.Infrastructure.Persistence.Ef;
using SIMS.Tests.Integration.Fixtures;

namespace SIMS.Tests.Integration.Controllers;

public class LanguageSwitcherTests
{
    private static HttpClient CreateClient(SimsWebApplicationFactory factory, bool allowAutoRedirect = true) =>
        factory.CreateClient(new WebApplicationFactoryClientOptions
        {
            AllowAutoRedirect = allowAutoRedirect,
            HandleCookies = true
        });

    [Fact]
    public async Task Login_ShouldRenderGlobeLanguageSwitcher_AndDefaultToEnglish()
    {
        using var factory = new SimsWebApplicationFactory(seedData: true);
        using var client = CreateClient(factory);

        var loginHtml = await client.GetStringAsync("/Account/Login");
        loginHtml.Should().Contain("lang=\"en\"");
        loginHtml.Should().Contain("data-lang-switcher");
        loginHtml.Should().Contain("data-lucide=\"globe\"");
        loginHtml.Should().Contain("Sign in to SIMS");
    }

    [Fact]
    public async Task SwitchingToVietnamese_OnLogin_ShouldTranslateAuthAndPersistAcrossDashboard()
    {
        using var factory = new SimsWebApplicationFactory(seedData: true);
        using var client = CreateClient(factory);

        // 1. Switch language to Vietnamese directly from Login page (anonymous)
        var loginHtml = await client.GetStringAsync("/Account/Login");
        var token = AuthTestHelper.ExtractAntiForgeryToken(loginHtml);

        var switchResp = await client.PostAsync("/Language/Set", new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["__RequestVerificationToken"] = token,
            ["lang"] = "vi",
            ["returnUrl"] = "/Account/Login"
        }));

        switchResp.StatusCode.Should().Be(HttpStatusCode.OK);
        var viLoginHtml = WebUtility.HtmlDecode(await switchResp.Content.ReadAsStringAsync());
        viLoginHtml.Should().Contain("lang=\"vi\"");
        viLoginHtml.Should().Contain("Đăng nhập SIMS");
        viLoginHtml.Should().Contain("Tiếng Việt");

        // 2. Log in as Student and verify Vietnamese persists into Dashboard & Transcript
        await AuthTestHelper.LoginAsAsync(client, SimsDbInitializer.DemoStudentEmail, SimsDbInitializer.DemoStudentPassword);
        var viDashHtml = WebUtility.HtmlDecode(await client.GetStringAsync("/Dashboard"));
        viDashHtml.Should().Contain("lang=\"vi\"");
        viDashHtml.Should().Contain("Không gian Sinh viên");
        viDashHtml.Should().Contain("Bảng điểm cá nhân");
        viDashHtml.Should().Contain("Đăng xuất");

        // 3. Switch back to English from Dashboard
        var dashToken = AuthTestHelper.ExtractAntiForgeryToken(viDashHtml);
        var backToEn = await client.PostAsync("/Language/Set", new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["__RequestVerificationToken"] = dashToken,
            ["lang"] = "en",
            ["returnUrl"] = "/Dashboard"
        }));
        backToEn.StatusCode.Should().Be(HttpStatusCode.OK);
        var enDashHtml = await backToEn.Content.ReadAsStringAsync();
        enDashHtml.Should().Contain("lang=\"en\"");
        enDashHtml.Should().Contain("Student workspace");
    }

    [Fact]
    public async Task LanguageSet_ExternalReturnUrl_ShouldNotOpenRedirect()
    {
        using var factory = new SimsWebApplicationFactory(seedData: true);
        using var client = CreateClient(factory, allowAutoRedirect: false);

        var loginResp = await client.GetAsync("/Account/Login");
        var html = await loginResp.Content.ReadAsStringAsync();
        var token = AuthTestHelper.ExtractAntiForgeryToken(html);

        var resp = await client.PostAsync("/Language/Set", new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["__RequestVerificationToken"] = token,
            ["lang"] = "vi",
            ["returnUrl"] = "https://evil.example/phish"
        }));

        resp.StatusCode.Should().Be(HttpStatusCode.Redirect);
        resp.Headers.Location?.ToString().Should().NotContain("evil.example");
    }

    [Fact]
    public async Task LanguageSet_WithStaleOrMissingAntiforgeryToken_ShouldNotReturn400()
    {
        using var factory = new SimsWebApplicationFactory(seedData: true);
        using var client = CreateClient(factory, allowAutoRedirect: false);

        // Simulates clicking the language switcher on a tab whose session expired or after a server restart
        var resp = await client.PostAsync("/Language/Set", new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["__RequestVerificationToken"] = "stale-or-expired-token",
            ["lang"] = "vi",
            ["returnUrl"] = "/Account/Login"
        }));

        resp.StatusCode.Should().Be(HttpStatusCode.Redirect);
        resp.Headers.Location?.ToString().Should().Be("/Account/Login");
        resp.Headers.GetValues("Set-Cookie").Should().Contain(c => c.Contains("SIMS.Lang=vi"));
    }
}
