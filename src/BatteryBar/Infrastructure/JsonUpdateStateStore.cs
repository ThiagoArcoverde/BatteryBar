using System.Diagnostics;
using System.Text.Json;
using BatteryBar.Core.Updates;

namespace BatteryBar.Infrastructure;

/// <summary>Kept apart from the settings, so a background check never writes over what the user is changing.</summary>
internal sealed class JsonUpdateStateStore(string path) : IUpdateStateStore
{
    private static readonly JsonSerializerOptions Options = new()
    {
        WriteIndented = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
    };

    public async Task<UpdateState> LoadAsync(CancellationToken cancellationToken)
    {
        try
        {
            await using var stream = File.OpenRead(path);
            return await JsonSerializer.DeserializeAsync<UpdateState>(stream, Options, cancellationToken) ?? new UpdateState();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException)
        {
            return new UpdateState();
        }
    }

    public async Task SaveAsync(UpdateState state, CancellationToken cancellationToken)
    {
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            var temp = path + ".tmp";
            await using (var stream = File.Create(temp))
            {
                await JsonSerializer.SerializeAsync(stream, state, Options, cancellationToken);
            }

            File.Move(temp, path, overwrite: true);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            Debug.WriteLine($"Update state not saved: {ex.Message}");
        }
    }
}
