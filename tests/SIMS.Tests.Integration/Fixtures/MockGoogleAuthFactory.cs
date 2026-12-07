// SIMS.Tests.Integration/Fixtures/MockGoogleAuthFactory.cs
// Dedicated WebApplicationFactory registering a deterministic mock "Google" external authentication handler
// so tests can exercise the full ExternalLogin -> ExternalLoginCallback -> AccountService pipeline without internet calls.

using System.Security.Claims;
using System.Text.Encodings.Web;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace SIMS.Tests.Integration.Fixtures;

public class MockGoogleIdentityState
{
    public string Email { get; set; } = "unregistered@gmail.com";
    public bool EmailVerified { get; set; } = true;
    public string ProviderKey { get; set; } = "google-sub-12345";
    public string FullName { get; set; } = "Google Test User";
}

public class MockGoogleAuthHandler : AuthenticationHandler<AuthenticationSchemeOptions>
{
    private readonly MockGoogleIdentityState _state;

    public MockGoogleAuthHandler(
        IOptionsMonitor<AuthenticationSchemeOptions> options,
        ILoggerFactory logger,
        UrlEncoder encoder,
        MockGoogleIdentityState state)
        : base(options, logger, encoder)
    {
        _state = state;
    }

    protected override Task<AuthenticateResult> HandleAuthenticateAsync()
    {
        return Task.FromResult(AuthenticateResult.NoResult());
    }

    protected override async Task HandleChallengeAsync(AuthenticationProperties properties)
    {
        var claims = new List<Claim>
        {
            new(ClaimTypes.NameIdentifier, _state.ProviderKey),
            new(ClaimTypes.Email, _state.Email),
            new(ClaimTypes.Name, _state.FullName),
            new("email_verified", _state.EmailVerified ? "true" : "false")
        };

        var identity = new ClaimsIdentity(claims, "Google");
        var principal = new ClaimsPrincipal(identity);

        // Sign into IdentityConstants.ExternalScheme exactly like real Google OAuth handler does
        var externalProps = new AuthenticationProperties(properties.Items);
        externalProps.Items["LoginProvider"] = "Google";
        await Context.SignInAsync(IdentityConstants.ExternalScheme, principal, externalProps);

        var redirectUri = properties.RedirectUri ?? "/Account/ExternalLoginCallback";
        Response.Redirect(redirectUri);
    }
}

public class MockGoogleWebApplicationFactory : SimsWebApplicationFactory
{
    public MockGoogleIdentityState GoogleState { get; } = new();

    public MockGoogleWebApplicationFactory(bool seedData = true) : base(seedData) { }

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        base.ConfigureWebHost(builder);

        builder.ConfigureServices(services =>
        {
            services.AddSingleton(GoogleState);
            services.AddTransient<MockGoogleAuthHandler>();
            services.PostConfigure<AuthenticationOptions>(options =>
            {
                if (options.SchemeMap.TryGetValue("Google", out var existing))
                {
                    existing.HandlerType = typeof(MockGoogleAuthHandler);
                }
                else
                {
                    options.AddScheme<MockGoogleAuthHandler>("Google", "Google");
                }
            });
        });
    }
}
