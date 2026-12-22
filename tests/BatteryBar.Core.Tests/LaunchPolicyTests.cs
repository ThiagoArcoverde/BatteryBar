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
        Assert.Equal(expected, LaunchPolicy.ViewFor(background, legacyStartup, firstRun));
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
