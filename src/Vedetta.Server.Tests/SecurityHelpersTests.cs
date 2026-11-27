using Vedetta.Server.Identity;
using Vedetta.Server.Security;

namespace Vedetta.Server.Tests;

public class SecurityHelpersTests
{
    [Theory]
    [InlineData("/", true)]
    [InlineData("/admin/users", true)]
    [InlineData("/account/manage?x=1", true)]
    [InlineData("//evil.example", false)]
    [InlineData("/\\evil.example", false)]
    [InlineData("https://evil.example", false)]
    [InlineData("admin/users", false)]
    [InlineData("", false)]
    [InlineData(null, false)]
    public void Only_local_urls_are_accepted_as_return_url(string? url, bool expected)
    {
        Assert.Equal(expected, UrlSafety.IsLocal(url));
    }

    [Fact]
    public void Unsafe_return_url_falls_back_to_root()
    {
        Assert.Equal("/", UrlSafety.LocalOrRoot("//evil.example"));
        Assert.Equal("/admin/audit", UrlSafety.LocalOrRoot("/admin/audit"));
    }

    [Fact]
    public void Setup_code_is_generated_formatted_and_matched()
    {
        var code = SetupCode.Generate();

        Assert.Equal(SetupCode.Length, code.Length);
        Assert.DoesNotContain('0', code);
        Assert.DoesNotContain('O', code);

        var formatted = SetupCode.Format(code);
        Assert.Equal(14, formatted.Length);
        Assert.True(SetupCode.Matches(formatted.ToLowerInvariant(), code));
        Assert.True(SetupCode.Matches(" " + formatted.Replace("-", " ") + " ", code));
        Assert.False(SetupCode.Matches("AAAA-AAAA-AAAA", "BBBBBBBBBBBB"));
        Assert.False(SetupCode.Matches(null, code));
    }

    [Fact]
    public void Totp_and_recovery_codes_are_normalized()
    {
        Assert.Equal("123456", TwoFactorCode.NormalizeTotp(" 123 456 "));
        Assert.Equal("123456", TwoFactorCode.NormalizeTotp("123-456"));
        Assert.Equal("ABCDE-FGHIJ", TwoFactorCode.NormalizeRecovery(" abcde-fghij "));
    }

    [Fact]
    public void Authenticator_key_and_uri_are_built_for_the_apps()
    {
        Assert.Equal("abcd efgh ij", TwoFactorCode.FormatKey("ABCDEFGHIJ"));

        var uri = TwoFactorCode.AuthenticatorUri("mario.rossi", "ABCDEFGH");
        Assert.Equal("otpauth://totp/Vedetta:mario.rossi?secret=ABCDEFGH&issuer=Vedetta&digits=6", uri);
    }

    [Fact]
    public void Qr_code_is_a_png_data_uri()
    {
        var dataUri = QrCodeImage.ToPngDataUri("otpauth://totp/Vedetta:test?secret=ABCDEFGH&issuer=Vedetta&digits=6");

        Assert.StartsWith("data:image/png;base64,", dataUri);
        var bytes = Convert.FromBase64String(dataUri["data:image/png;base64,".Length..]);
        Assert.Equal(new byte[] { 0x89, 0x50, 0x4E, 0x47 }, bytes[..4]);
    }

    [Fact]
    public void Identity_errors_are_in_italian()
    {
        var describer = new ItalianIdentityErrorDescriber();

        Assert.Equal("La password deve contenere almeno 12 caratteri.", describer.PasswordTooShort(12).Description);
        Assert.Contains("già in uso", describer.DuplicateUserName("admin").Description);
    }

    [Fact]
    public void Roles_have_italian_labels()
    {
        Assert.Equal("Amministratore", AppRoles.Describe(AppRoles.Admin));
        Assert.Equal("Sola lettura", AppRoles.Describe(AppRoles.Viewer));
        Assert.Equal("Nessuno", AppRoles.Describe(null));
    }
}
