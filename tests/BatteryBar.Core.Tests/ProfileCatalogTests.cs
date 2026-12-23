using BatteryBar.Core.Hid;

namespace BatteryBar.Core.Tests;

public sealed class ProfileCatalogTests : IDisposable
{
    private static readonly HidBatteryProfile BuiltIn =
        HidProfileFile.Parse(Json("Built in", "0x5678", request: true)).Profiles.Single();

    private readonly string _directory = Path.Combine(Path.GetTempPath(), $"batterybar-tests-{Guid.NewGuid():N}");
    private readonly ProfileCatalog _catalog;

    public ProfileCatalogTests() => _catalog = new ProfileCatalog(_directory, [BuiltIn]);

    public void Dispose()
    {
        if (Directory.Exists(_directory))
        {
            Directory.Delete(_directory, recursive: true);
        }
    }

    private static string Json(string name, string product, bool request = false, string? page = null) => $$"""
        {
          "name": "{{name}}", "vendorId": "0x1234", "productIds": ["{{product}}"],
          {{(page is null ? "" : $"\"usagePage\": \"{page}\",")}}
          {{(request ? "\"request\": { \"data\": \"05-01\" }," : "")}}
          "response": { "batteryOffset": 1 }
        }
        """;

    private InstalledProfile Install(string json) => _catalog.Install(_catalog.Check(json).Installation!);

    private string[] Files() => [.. Directory.GetFiles(_directory).Select(f => Path.GetFileName(f)).Order(StringComparer.Ordinal)];

    private void Write(string name, string text)
    {
        Directory.CreateDirectory(_directory);
        File.WriteAllText(Path.Combine(_directory, name), text);
    }

    [Fact]
    public void Works_without_the_folder()
    {
        _catalog.Reload();

        Assert.Empty(_catalog.Installed);
        Assert.Same(BuiltIn, Assert.Single(_catalog.Profiles));
        Assert.False(Directory.Exists(_directory));
    }

    [Fact]
    public void Installed_profile_is_in_use_right_away_and_before_the_built_in_ones()
    {
        var installed = Install(Json("Rato Ção 1", "0x1"));

        Assert.Equal("Rato Ção 1", installed.Name);
        Assert.Equal(["rato-o-1-1234-0001.json"], Files());
        Assert.Equal(["Rato Ção 1", "Built in"], _catalog.Profiles.Select(p => p.Name));
    }

    [Fact]
    public void Name_from_a_profile_cannot_leave_the_folder()
    {
        Install(Json("../../evil", "0x1"));
        Install(Json("CON", "0x2"));

        Assert.Equal(["con-1234-0002.json", "evil-1234-0001.json"], Files());
    }

    [Fact]
    public void Checking_changes_nothing()
    {
        var (installation, problem) = _catalog.Check(Json("Mouse", "0x1"));

        Assert.Null(problem);
        Assert.False(installation!.NeedsConfirmation);
        Assert.Equal(["1234:0001"], installation.Devices);
        Assert.False(Directory.Exists(_directory));
    }

    [Fact]
    public void Reports_what_is_wrong()
    {
        var (installation, problem) = _catalog.Check("""{ "vendorId": "0x1234" }""");

        Assert.Null(installation);
        Assert.Equal(new ProfileProblem(ProfileProblemKind.Missing, "productIds"), problem);
    }

    [Fact]
    public void Profile_that_sends_commands_needs_confirmation()
    {
        var installation = _catalog.Check(Json("Mouse", "0x1", request: true)).Installation!;

        Assert.True(installation.NeedsConfirmation);
        Assert.Equal(["05 01"], installation.Commands);
    }

    [Fact]
    public void Profile_for_a_built_in_device_needs_confirmation()
    {
        var installation = _catalog.Check(Json("Mine", "0x5678")).Installation!;

        Assert.True(installation.OverridesBuiltIn);
        Assert.True(installation.NeedsConfirmation);
        Assert.Empty(installation.Replaces);
    }

    [Theory]
    [InlineData("```json\n{0}\n```")]
    [InlineData("\n```\r\n{0}\r\n```\r\n")]
    [InlineData("  {0}  ")]
    public void Accepts_a_profile_copied_from_a_comment(string around) =>
        Assert.Null(_catalog.Check(around.Replace("{0}", Json("Mouse", "0x1"))).Problem);

    [Fact]
    public void New_profile_replaces_the_one_for_the_same_device()
    {
        var old = Install(Json("Old", "0x1", page: "FF00"));
        Install(Json("Other interface", "0x1", page: "FF01"));
        Install(Json("Other device", "0x2"));

        var installation = _catalog.Check(Json("New", "0x1", page: "0xFF00")).Installation!;

        Assert.Same(old, Assert.Single(installation.Replaces));
        Assert.True(installation.NeedsConfirmation);
        _catalog.Install(installation);
        Assert.Equal(["New", "Other device", "Other interface"], _catalog.Installed.Select(f => f.Name));
    }

    [Fact]
    public void Same_profile_can_be_installed_again()
    {
        Install(Json("Mouse", "0x1"));
        Install(Json("Mouse", "0x1"));

        Assert.Equal(["mouse-1234-0001.json"], Files());
    }

    [Fact]
    public void Equal_file_names_for_different_interfaces_do_not_collide()
    {
        Install(Json("Mouse", "0x1", page: "1"));
        Install(Json("Mouse", "0x1", page: "2"));

        Assert.Equal(["mouse-1234-0001-2.json", "mouse-1234-0001.json"], Files());
    }

    [Fact]
    public void Nothing_changes_when_the_old_file_cannot_be_deleted()
    {
        Install(Json("Old", "0x1"));
        var catalog = new ProfileCatalog(_directory, [], _ => throw new IOException());
        catalog.Reload();

        Assert.Throws<IOException>(() => catalog.Install(catalog.Check(Json("New", "0x1")).Installation!));

        Assert.Equal(["old-1234-0001.json"], Files());
        Assert.Equal("Old", Assert.Single(catalog.Profiles).Name);
    }

    [Fact]
    public void Removed_profile_is_not_used_any_more()
    {
        var file = Install(Json("Mouse", "0x1"));

        _catalog.Remove(file);

        Assert.Empty(Files());
        Assert.Empty(_catalog.Installed);
        Assert.Same(BuiltIn, Assert.Single(_catalog.Profiles));
    }

    [Fact]
    public void Removing_a_file_that_is_already_gone_is_fine()
    {
        var file = Install(Json("Mouse", "0x1"));
        File.Delete(Path.Combine(_directory, file.FileName));

        _catalog.Remove(file);

        Assert.Empty(_catalog.Installed);
    }

    [Fact]
    public void Files_put_in_the_folder_by_hand_are_listed_even_with_a_problem()
    {
        Write("a.json", Json("Mouse", "0x1"));
        Write("b.json", "oops");
        Write("notes.txt", "not a profile");

        _catalog.Reload();

        Assert.Equal(["Mouse", "b.json"], _catalog.Installed.Select(f => f.Name));
        Assert.Equal(ProfileProblemKind.NotJson, _catalog.Installed[1].Content.Problem!.Kind);
        Assert.Equal(2, _catalog.Profiles.Count);
    }

    [Fact]
    public void Unchanged_files_keep_their_instances()
    {
        Write("a.json", Json("A", "0x1"));
        Write("b.json", Json("B", "0x2"));
        _catalog.Reload();
        var before = _catalog.Profiles;

        Write("b.json", Json("B2", "0x2"));
        _catalog.Reload();

        Assert.Same(before[0], _catalog.Profiles[0]);
        Assert.NotSame(before[1], _catalog.Profiles[1]);
        Assert.Same(before[2], _catalog.Profiles[2]);
    }

    [Fact]
    public void Huge_file_is_not_read()
    {
        Write("a.json", new string(' ', HidProfileFile.MaxLength + 1));

        _catalog.Reload();

        Assert.Equal(ProfileProblemKind.Unreadable, Assert.Single(_catalog.Installed).Content.Problem!.Kind);
    }

    [Fact]
    public void Status_of_an_installed_profile()
    {
        var file = Install(Json("Mouse", "0x1", page: "FF00"));
        var device = ConnectedDevice.From([ConnectedDeviceTests.Collection(0x1234, 1, 0x000A)]);
        BatteryReading[] readings = [new("usb:1234:0001", "Mouse", 50, "HID profile", DateTimeOffset.UnixEpoch)];

        Assert.Equal(ProfileStatus.NotConnected, ProfileCatalog.StatusOf(file, [], readings));
        Assert.Equal(ProfileStatus.NoAnswer, ProfileCatalog.StatusOf(file, device, []));
        Assert.Equal(ProfileStatus.Working, ProfileCatalog.StatusOf(file, device, readings));
        // Made before the profile was installed, or by another source: not proof that the profile works.
        Assert.Equal(ProfileStatus.NoAnswer, ProfileCatalog.StatusOf(file, device, readings, DateTimeOffset.UnixEpoch.AddSeconds(1)));
        Assert.Equal(ProfileStatus.NoAnswer, ProfileCatalog.StatusOf(file, device, [readings[0] with { Source = "HID" }]));
        Write("bad.json", "oops");
        _catalog.Reload();
        Assert.Equal(ProfileStatus.Unusable, ProfileCatalog.StatusOf(_catalog.Installed[0], device, readings));
    }

    private static BatteryReading Reading(int percent, string source = "HID profile") =>
        new("usb:1234:0001", "Mouse", percent, source, DateTimeOffset.UnixEpoch);

    [Fact]
    public void Detected_profile_is_marked_until_it_is_confirmed_at_another_level()
    {
        var file = _catalog.Install(_catalog.Check(Json("Mouse", "0x1")).Installation!, testLevel: 42);
        var inUse = _catalog.Profiles[0];

        Assert.Equal(["mouse-1234-0001.testing-42.json"], Files());
        Assert.Equal(42, file.TestLevel);
        Assert.True(_catalog.IsBeingTested(Reading(42)));
        Assert.False(_catalog.IsBeingTested(Reading(42, "HID")));
        Assert.False(file.CanBeConfirmedBy(null));
        Assert.False(file.CanBeConfirmedBy(Reading(42)));
        Assert.Throws<ArgumentException>(() => _catalog.Confirm(file, Reading(42)));

        var confirmed = _catalog.Confirm(file, Reading(41));

        Assert.Equal(["mouse-1234-0001.json"], Files());
        Assert.Null(confirmed.TestLevel);
        Assert.False(_catalog.IsBeingTested(Reading(41)));
        Assert.Same(confirmed, Assert.Single(_catalog.Installed));
        // Another instance would make the provider start over.
        Assert.Same(inUse, _catalog.Profiles[0]);
        Assert.Contains("0x1234", _catalog.TextOf(confirmed));
    }

    [Fact]
    public void Profile_being_tested_stays_so_after_a_restart_and_can_be_discarded()
    {
        _catalog.Install(_catalog.Check(Json("Mouse", "0x1")).Installation!, testLevel: 100);
        var restarted = new ProfileCatalog(_directory, [BuiltIn]);
        restarted.Reload();

        var file = Assert.Single(restarted.Installed);
        Assert.Equal(100, file.TestLevel);

        restarted.Remove(file);

        Assert.Empty(Files());
        Assert.Same(BuiltIn, Assert.Single(restarted.Profiles));
    }

    [Fact]
    public void Profile_somebody_made_cannot_be_confirmed()
    {
        var file = Install(Json("Mouse", "0x1"));

        Assert.Null(file.TestLevel);
        Assert.Throws<ArgumentException>(() => _catalog.Confirm(file, Reading(41)));
    }
}
