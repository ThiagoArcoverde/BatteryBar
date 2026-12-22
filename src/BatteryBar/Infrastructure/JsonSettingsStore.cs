using System.Text.Json;
using System.Text.Json.Serialization;
using BatteryBar.Core;

namespace BatteryBar.Infrastructure;

internal sealed class JsonSettingsStore(string path) : ISettingsStore
{
    private static readonly JsonSerializerOptions Options = new()
    {
        WriteIndented = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        Converters = { new JsonStringEnumConverter() },
    };

    public bool Exists => File.Exists(path);

    public async Task<AppSettings> LoadAsync(CancellationToken cancellationToken)
    {
        if (!Exists)
        {
            return new AppSettings();
        }

        try
        {
            await using var stream = File.OpenRead(path);
            var settings = await JsonSerializer.DeserializeAsync<AppSettings>(stream, Options, cancellationToken);
            return (settings ?? new AppSettings()).Normalized();
        }
        catch (JsonException)
        {
            // A corrupt file must not keep the app from starting; it is overwritten on the next save.
            return new AppSettings();
        }
    }

    public async Task SaveAsync(AppSettings settings, CancellationToken cancellationToken)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        var temp = path + ".tmp";
        await using (var stream = File.Create(temp))
        {
            await JsonSerializer.SerializeAsync(stream, settings, Options, cancellationToken);
        }

        File.Move(temp, path, overwrite: true);
    }
}
