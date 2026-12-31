using Microsoft.Extensions.Options;
using SalesSystem.Infrastructure.Security;
using Xunit;

namespace SalesSystem.UnitTests;

public sealed class JwtSigningKeyValidatorTests
{
    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public void MissingOrBlankKey_IsRejected_WithoutExposingSecret(string? key)
    {
        var ok = JwtSigningKeyValidator.TryValidate(key, out var message);

        Assert.False(ok);
        Assert.Contains("missing", message, StringComparison.OrdinalIgnoreCase);
    }

    [Theory]
    [InlineData("CHANGE_THIS_IN_PRODUCTION_TO_A_LONG_SECRET_KEY_32_CHARS_MIN")]
    [InlineData("placeholder_signing_key_that_is_over_32_bytes_long")]
    [InlineData("REPLACE_WITH_PRODUCTION_SIGNING_KEY_OVER_32_CHARS")]
    [InlineData("YOUR_SECRET_SIGNING_KEY_MUST_BE_CHANGED_HERE_12345")]
    public void PlaceholderKey_IsRejected_WithoutExposingSecret(string key)
    {
        var ok = JwtSigningKeyValidator.TryValidate(key, out var message);

        Assert.False(ok);
        Assert.Contains("placeholder", message, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain(key, message, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("short_key_123456")]
    [InlineData("aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaa")]
    [InlineData("Abcd1234Abcd1234Abcd1234Abcd1234")]
    [InlineData("01234567890123456789012345678901")]
    [InlineData("0123456789abcdefghijklmnopqrstuvwxyz")]
    public void WeakOrShortKey_IsRejected_WithoutExposingSecret(string key)
    {
        var ok = JwtSigningKeyValidator.TryValidate(key, out var message);

        Assert.False(ok);
        Assert.DoesNotContain(key, message, StringComparison.Ordinal);
    }

    [Fact]
    public void StrongRandomKey_PassesValidatorAndOptionsValidation()
    {
        const string strongKey = "k9$mP2#xQ8@vL5!zR7*nW4^bC1&jF6%tY3+hD0~sA9=uE2";

        var ok = JwtSigningKeyValidator.TryValidate(strongKey, out var message);
        Assert.True(ok);
        Assert.Equal(string.Empty, message);

        var options = new JwtOptions
        {
            Issuer = "SalesManagementSystem.Api",
            Audience = "SalesManagementSystem.Clients",
            SigningKey = strongKey,
            AccessTokenMinutes = 15
        };

        var validationResult = new JwtOptionsValidator().Validate(Options.DefaultName, options);
        Assert.True(validationResult.Succeeded);

        JwtOptionsValidator.ValidateAndThrow(options);
    }
}
