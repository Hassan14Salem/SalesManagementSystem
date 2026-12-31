using SalesSystem.Infrastructure.Security;
using Xunit;

namespace SalesSystem.UnitTests;

public sealed class PasswordHasherTests
{
    [Fact]
    public void HashAndVerify_ValidatesCorrectPasswordAndRejectsIncorrect()
    {
        var hasher = new Pbkdf2PasswordHasher();
        var hash1 = hasher.HashPassword("StrongP@ss123");
        var hash2 = hasher.HashPassword("StrongP@ss123");

        Assert.NotEqual(hash1, hash2);
        Assert.True(hasher.VerifyPassword("StrongP@ss123", hash1));
        Assert.False(hasher.VerifyPassword("WrongPassword", hash1));
    }
}
