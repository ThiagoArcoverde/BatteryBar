namespace BatteryBar.Core.Tests;

public class LaunchPolicyTests
{
    private const string Executable = @"C:\Users\Ana Lima\Programs\BatteryBar\BatteryBar.exe";

    [Theory]
    [InlineData(false)]
    [InlineData(false, "--other")]
    [InlineData(true, "--background")]
    [InlineData(true, "--other", "--BACKGROUND")]
    public void Recognizes_the_background_argument(bool expected, params string[] arguments)
    {
        Assert.Equal(expected, LaunchPolicy.IsBackground(arguments));
    }

    [Theory]
    [InlineData(false, false, true, LaunchView.Welcome)]
    [InlineData(false, false, false, LaunchView.Settings)]
    [InlineData(true, false, false, LaunchView.None)]
    [InlineData(true, false, true, LaunchView.None)]
    [InlineData(false, true, false, LaunchView.None)]
    [InlineData(false, true, true, LaunchView.None)]
    public void Opens_the_window_only_when_the_user_launched_the_app(
        bool background, bool legacyStartup, bool firstRun, LaunchView expected)
    {
        Assert.Equal(expected, LaunchPolicy.ViewFor(background, legacyStartup, firstRun, updated: false));
    }

    [Theory]
    [InlineData(true, LaunchView.None)]
    [InlineData(false, LaunchView.Settings)]
    public void After_an_update_only_the_background_argument_decides(bool background, LaunchView expected)
    {
        foreach (var other in new[] { false, true })
        {
            Assert.Equal(expected, LaunchPolicy.ViewFor(background, legacyStartup: other, firstRun: other, updated: true));
        }
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void Update_arguments_carry_the_token_and_whether_the_window_was_open(bool settingsOpen)
    {
        var token = Guid.NewGuid();

        var arguments = LaunchPolicy.UpdateArguments(token, settingsOpen).Split(' ');

        Assert.Equal(token, LaunchPolicy.UpdateToken(arguments));
        Assert.Equal(!settingsOpen, LaunchPolicy.IsBackground(arguments));
    }

    [Fact]
    public void Update_arguments_keep_the_format_published_versions_send()
    {
        var token = Guid.Parse("0123456789abcdef0123456789abcdef");

        Assert.Equal("--updated 0123456789abcdef0123456789abcdef", LaunchPolicy.UpdateArguments(token, settingsOpen: true));
        Assert.Equal(
            "--updated 0123456789abcdef0123456789abcdef --background",
            LaunchPolicy.UpdateArguments(token, settingsOpen: false));
    }

    [Theory]
    [InlineData]
    [InlineData("--background")]
    [InlineData("--updated")]
    [InlineData("--updated", "--background")]
    [InlineData("--updated", "../name")]
    public void Any_other_launch_has_no_update_token(params string[] arguments)
    {
        Assert.Null(LaunchPolicy.UpdateToken(arguments));
    }

    [Fact]
    public void Startup_command_quotes_the_path_and_starts_in_the_background()
    {
        Assert.Equal($"\"{Executable}\" --background", LaunchPolicy.StartupCommand(Executable));
    }

    [Theory]
    [InlineData("\"" + Executable + "\"", true)]
    [InlineData(Executable, true)]
    [InlineData(@"""c:\users\ana lima\programs\batterybar\batterybar.exe""", true)]
    [InlineData("\"" + Executable + "\" --background", false)]
    [InlineData(@"""D:\Other\BatteryBar.exe""", false)]
    [InlineData("", false)]
    [InlineData(null, false)]
    public void Only_an_old_entry_for_this_executable_is_legacy(string? command, bool expected)
    {
        Assert.Equal(expected, LaunchPolicy.IsLegacyStartupCommand(command, Executable));
    }

    [Fact]
    public void A_migrated_entry_is_no_longer_legacy()
    {
        Assert.False(LaunchPolicy.IsLegacyStartupCommand(LaunchPolicy.StartupCommand(Executable), Executable));
    }
}
