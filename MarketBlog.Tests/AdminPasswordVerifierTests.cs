using MarketBlog;
using NUnit.Framework;

namespace MarketBlog.Tests;

[TestFixture]
public class AdminPasswordVerifierTests
{
    [Test]
    public void Verify_WhenPasswordMatches_ReturnsTrue()
    {
        // Arrange
        const string configuredPassword = "a-long-local-admin-password";
        const string suppliedPassword = "a-long-local-admin-password";

        // Act
        var result = AdminPasswordVerifier.Verify(configuredPassword, suppliedPassword);

        // Assert
        Assert.That(result, Is.True);
    }

    [Test]
    public void Verify_WhenPasswordDoesNotMatch_ReturnsFalse()
    {
        // Arrange
        const string configuredPassword = "correct-password";
        const string suppliedPassword = "incorrect-password";

        // Act
        var result = AdminPasswordVerifier.Verify(configuredPassword, suppliedPassword);

        // Assert
        Assert.That(result, Is.False);
    }

    [TestCase(null)]
    [TestCase("")]
    public void Verify_WhenEitherPasswordIsMissing_ReturnsFalse(string? password)
    {
        // Arrange
        const string configuredPassword = "configured-password";

        // Act
        var missingConfiguredResult = AdminPasswordVerifier.Verify(password, configuredPassword);
        var missingSuppliedResult = AdminPasswordVerifier.Verify(configuredPassword, password);

        // Assert
        Assert.That(missingConfiguredResult, Is.False);
        Assert.That(missingSuppliedResult, Is.False);
    }
}
