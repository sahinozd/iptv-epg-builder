using Xunit;

namespace EpgBuilder.Tests;

public class AppVersionTests
{
    [Theory]
    [InlineData("1.1.0", "v1.1.0")]
    [InlineData("1.1.0+9d1a86a", "v1.1.0 · 9d1a86a")]
    [InlineData("1.1.0+9d1a86a1234567890abcdef1234567890abcd", "v1.1.0 · 9d1a86a")]
    [InlineData("1.1.0+9d1a86a-dirty", "v1.1.0 · 9d1a86a (modified)")]
    public void Format(string informational, string expected) => Assert.Equal(expected, AppVersion.Format(informational));

    [Fact]
    public void ComesFromTheProjectFile() => Assert.StartsWith("1.1.0", AppVersion.Full);
}
