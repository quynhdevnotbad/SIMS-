// SIMS.Tests.Integration/Fixtures/AuthTestHelper.cs
// Shared HTTP authentication helper extracting ASP.NET Core AntiForgeryToken from HTML forms for real cookie-based login/register/logout tests.

using System.Net;
using System.Text.RegularExpressions;
using FluentAssertions;

namespace SIMS.Tests.Integration.Fixtures;

public static partial class AuthTestHelper
{
    [GeneratedRegex(@"name=""__RequestVerificationToken""[^>]*value=""([^""]+)""", RegexOptions.IgnoreCase)]
    private static partial Regex AntiForgeryRegex();

    public static string ExtractAntiForgeryToken(string html)
    {
        var match = AntiForgeryRegex().Match(html);
        match.Success.Should().BeTrue("HTML form should include an AntiForgeryToken input.");
        return match.Groups[1].Value;
    }

    public static async Task<HttpResponseMessage> PostLoginAsync(
        HttpClient client,
        string email,
        string password,
        bool rememberMe = false)
    {
        var getResp = await client.GetAsync("/Account/Login");
        getResp.StatusCode.Should().Be(HttpStatusCode.OK);
        var html = await getResp.Content.ReadAsStringAsync();
        var token = ExtractAntiForgeryToken(html);

        var form = new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["__RequestVerificationToken"] = token,
            ["Email"] = email,
            ["Password"] = password,
            ["RememberMe"] = rememberMe ? "true" : "false"
        });

        return await client.PostAsync("/Account/Login", form);
    }

    public static async Task LoginAsAsync(HttpClient client, string email, string password)
    {
        var resp = await PostLoginAsync(client, email, password);
        resp.StatusCode.Should().Be(HttpStatusCode.OK,
            $"Login as {email} should succeed and follow redirect to /Dashboard.");
    }

    public static async Task<HttpResponseMessage> PostLogoutAsync(HttpClient client)
    {
        var dashResp = await client.GetAsync("/Dashboard");
        dashResp.StatusCode.Should().Be(HttpStatusCode.OK);
        var html = await dashResp.Content.ReadAsStringAsync();
        var token = ExtractAntiForgeryToken(html);

        var form = new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["__RequestVerificationToken"] = token
        });
        return await client.PostAsync("/Account/Logout", form);
    }
}
