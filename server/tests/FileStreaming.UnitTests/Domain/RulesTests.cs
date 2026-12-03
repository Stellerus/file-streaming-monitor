using FileStreaming.Application.Sessions;

namespace FileStreaming.UnitTests.Domain;

public class FileNameRulesTests
{
    [Theory]
    [InlineData("lecture.mp4", true)]
    [InlineData("archive 2026.zip", true)]
    [InlineData("..", false)]
    [InlineData(".", false)]
    [InlineData("../secret.txt", false)]
    [InlineData("..\\secret.txt", false)]
    [InlineData("sub/file.txt", false)]
    [InlineData("nul\0.txt", false)]
    [InlineData(".env", false)]
    [InlineData("", false)]
    [InlineData("   ", false)]
    [InlineData(null, false)]
    public void Only_bare_visible_file_names_are_valid(string? name, bool valid) =>
        Assert.Equal(valid, FileNameRules.IsValid(name));

    [Fact]
    public void Short_names_are_stored_as_they_are() => Assert.Equal("a.bin", FileNameRules.ForRecord("a.bin"));
}

public class SessionStatusTests
{
    [Theory]
    [InlineData("active", true)]
    [InlineData("completed", true)]
    [InlineData("interrupted", true)]
    [InlineData("failed", true)]
    [InlineData("paused", false)]
    [InlineData("ACTIVE", false)]
    [InlineData(null, false)]
    public void Only_the_four_states_are_known(string? status, bool known) =>
        Assert.Equal(known, SessionStatus.IsKnown(status));
}

public class StatisticsRulesTests
{
    [Theory]
    [InlineData(0, 0, 0.0)]
    [InlineData(1, 2, 0.5)]
    [InlineData(1, 3, 0.3333)]
    [InlineData(3, 3, 1.0)]
    public void Error_rate_is_failed_among_ended_rounded_to_four_decimals(int failed, int ended, double expected) =>
        Assert.Equal(expected, StatisticsRules.ErrorRate(failed, ended));
}
