using BatteryBar.Core.Hid;

namespace BatteryBar.Core.Tests;

public class HidProfileFileTests
{
    private const string Valid = """
        {
          "name": "Mouse", "kind": "mouse", "vendorId": "0x1234", "productIds": ["0x5678", "9ABC"],
          "usagePage": "0xFF00", "usage": "1",
          "request": { "type": "output", "data": "05 01" },
          "response": { "type": "input", "match": "05 ?? 02", "batteryOffset": 3, "batteryMax": 100, "batteryMin": 1,
                        "statusOffset": 4, "chargingStatus": ["01"], "fullStatus": ["0x02"], "ignoreStatus": ["1A"] },
          "timeoutMs": 500, "maxAgeSeconds": 60
        }
        """;

    private static ProfileProblem? ProblemWith(string from, string to)
    {
        Assert.Contains(from, Valid);
        return HidProfileFile.Parse(Valid.Replace(from, to)).Problem;
    }

    [Fact]
    public void Built_in_profiles_have_no_problem()
    {
        var files = Directory.GetFiles(Path.Combine(AppContext.BaseDirectory, "profiles"), "*.json");

        Assert.NotEmpty(files);
        Assert.All(files, f => Assert.Null(HidProfileFile.Parse(File.ReadAllText(f)).Problem));
    }

    [Theory]
    [InlineData("""{ "vendorId": "1", "productIds": ["0"], "response": { "batteryOffset": 1 } }""")]
    [InlineData("""// comment""" + "\n" + """[{ "VendorId": "0x1", "ProductIds": ["2"], "Response": { "BatteryOffset": 1, }, },]""")]
    public void Accepts_the_smallest_profile(string json)
    {
        var content = HidProfileFile.Parse(json);

        Assert.Null(content.Problem);
        Assert.Single(content.Profiles);
    }

    [Theory]
    [InlineData("")]
    [InlineData("hello")]
    [InlineData("{ \"vendorId\": ")]
    [InlineData("<html></html>")]
    public void Text_that_is_not_json(string text) =>
        Assert.Equal(new ProfileProblem(ProfileProblemKind.NotJson), HidProfileFile.Parse(text).Problem);

    [Theory]
    [InlineData("[]")]
    [InlineData("null")]
    [InlineData("[null]")]
    [InlineData("42")]
    [InlineData("[\"mouse\"]")]
    public void Json_without_a_profile(string text) =>
        Assert.Equal(new ProfileProblem(ProfileProblemKind.Empty), HidProfileFile.Parse(text).Problem);

    [Theory]
    [InlineData("\"vendorId\": \"0x1234\",", "", "vendorId")]
    [InlineData("\"vendorId\": \"0x1234\"", "\"vendorId\": null", "vendorId")]
    [InlineData("\"productIds\"", "\"productId\"", "productIds")]
    [InlineData("\"response\"", "\"answer\"", "response")]
    [InlineData("\"batteryOffset\": 3,", "", "response.batteryOffset")]
    [InlineData("\"data\": \"05 01\"", "\"date\": \"05 01\"", "request.data")]
    public void Missing_field(string from, string to, string field) =>
        Assert.Equal(new ProfileProblem(ProfileProblemKind.Missing, field), ProblemWith(from, to));

    [Theory]
    [InlineData("\"0x1234\"", "\"mouse\"", "vendorId")]
    [InlineData("\"0x1234\"", "\"0x12345\"", "vendorId")]
    [InlineData("\"0x1234\"", "\"FFFFFFFF\"", "vendorId")]
    [InlineData("\"0x1234\"", "1234", "vendorId")]
    [InlineData("[\"0x5678\", \"9ABC\"]", "[]", "productIds")]
    [InlineData("\"9ABC\"", "\"\"", "productIds")]
    [InlineData("\"9ABC\"", "null", "productIds")]
    [InlineData("[\"0x5678\", \"9ABC\"]", "\"0x5678\"", "productIds")]
    [InlineData("\"kind\": \"mouse\"", "\"kind\": \"toaster\"", "kind")]
    [InlineData("\"kind\": \"mouse\"", "\"kind\": 99", "kind")]
    [InlineData("\"0xFF00\"", "\"vendor\"", "usagePage")]
    [InlineData("\"usage\": \"1\"", "\"usage\": \"-1\"", "usage")]
    [InlineData("\"type\": \"output\"", "\"type\": \"input\"", "request.type")]
    [InlineData("\"05 01\"", "\"\"", "request.data")]
    [InlineData("\"05 01\"", "\"05 1\"", "request.data")]
    [InlineData("\"05 01\"", "\"0x05 0x01\"", "request.data")]
    [InlineData("\"05 01\"", "\"05 ??\"", "request.data")]
    [InlineData("\"type\": \"input\"", "\"type\": \"output\"", "response.type")]
    [InlineData("\"05 ?? 02\"", "\"05 ? 02\"", "response.match")]
    [InlineData("\"05 ?? 02\"", "\"05 zz\"", "response.match")]
    [InlineData("\"batteryOffset\": 3", "\"batteryOffset\": 0", "response.batteryOffset")]
    [InlineData("\"batteryOffset\": 3", "\"batteryOffset\": -1", "response.batteryOffset")]
    [InlineData("\"batteryOffset\": 3", "\"batteryOffset\": \"three\"", "response.batteryOffset")]
    [InlineData("\"batteryMax\": 100", "\"batteryMax\": 0", "response.batteryMax")]
    [InlineData("\"batteryMax\": 100", "\"batteryMax\": 1000", "response.batteryMax")]
    [InlineData("\"batteryMin\": 1", "\"batteryMin\": 101", "response.batteryMin")]
    [InlineData("\"statusOffset\": 4", "\"statusOffset\": -4", "response.statusOffset")]
    [InlineData("[\"01\"]", "[\"on\"]", "response.chargingStatus")]
    [InlineData("[\"0x02\"]", "[\"100\"]", "response.fullStatus")]
    [InlineData("[\"1A\"]", "[null]", "response.ignoreStatus")]
    [InlineData("\"timeoutMs\": 500", "\"timeoutMs\": -5", "timeoutMs")]
    [InlineData("\"timeoutMs\": 500", "\"timeoutMs\": 3600000", "timeoutMs")]
    [InlineData("\"maxAgeSeconds\": 60", "\"maxAgeSeconds\": 0", "maxAgeSeconds")]
    public void Value_that_cannot_work(string from, string to, string field) =>
        Assert.Equal(field, Assert.IsType<ProfileProblem>(ProblemWith(from, to)) is { Kind: ProfileProblemKind.Invalid } p ? p.Field : null);

    [Fact]
    public void Problem_in_a_later_profile_rejects_the_whole_file()
    {
        var content = HidProfileFile.Parse($"[{Valid}, {Valid.Replace("0x1234", "x")}]");

        Assert.Empty(content.Profiles);
        Assert.Equal(new ProfileProblem(ProfileProblemKind.Invalid, "vendorId"), content.Problem);
    }

    [Fact]
    public void Huge_text_is_not_parsed() =>
        Assert.Equal(ProfileProblemKind.Unreadable, HidProfileFile.Parse(new string(' ', HidProfileFile.MaxLength + 1)).Problem!.Kind);

    [Fact]
    public void Whatever_is_accepted_can_be_used()
    {
        var profile = HidProfileFile.Parse(Valid.Replace("05 01", "05-01").Replace("05 ?? 02", "05??02")).Profiles.Single();

        Assert.True(profile.Matches(0x1234, 0x9ABC, 0xFF00, 1));
        Assert.Equal([5, 1, 0], profile.BuildRequest(3)!);
        Assert.True(profile.TryDecode([5, 9, 2, 80, 1], out var state));
        Assert.Equal(new HidBatteryState(80, true), state);
    }
}
