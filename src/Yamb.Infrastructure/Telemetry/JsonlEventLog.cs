using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace Yamb.Infrastructure.Telemetry;

/// <summary>
/// Small append-only JSONL log used for local analytics and domain events.
/// Telemetry is best-effort: a full disk or locked file never breaks a game.
/// </summary>
public sealed class JsonlEventLog
{
    private readonly string _path;
    private readonly int _maxLines;
    private readonly SemaphoreSlim _gate = new(1, 1);
    private readonly ILogger _logger;

    private static readonly JsonSerializerOptions SerializerOptions = new()
    {
        Converters = { new JsonStringEnumConverter() }
    };

    public JsonlEventLog(string path, int maxLines = 5000, ILogger? logger = null)
    {
        _path = path;
        _maxLines = maxLines;
        _logger = logger ?? NullLogger.Instance;
    }

    public async Task AppendAsync(object payload, CancellationToken cancellationToken = default)
    {
        await _gate.WaitAsync(cancellationToken);
        try
        {
            var directory = Path.GetDirectoryName(_path);
            if (!string.IsNullOrEmpty(directory)) Directory.CreateDirectory(directory);

            string line = JsonSerializer.Serialize(payload, payload.GetType(), SerializerOptions);
            await File.AppendAllTextAsync(_path, line + Environment.NewLine, cancellationToken);
            await TrimAsync(cancellationToken);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or NotSupportedException)
        {
            _logger.LogWarning(ex, "Telemetry could not be written to {Path}.", _path);
        }
        finally
        {
            _gate.Release();
        }
    }

    private async Task TrimAsync(CancellationToken cancellationToken)
    {
        string[] lines = await File.ReadAllLinesAsync(_path, cancellationToken);
        if (lines.Length <= _maxLines) return;

        string temporary = _path + ".tmp";
        await File.WriteAllLinesAsync(temporary, lines.TakeLast(_maxLines), cancellationToken);
        File.Move(temporary, _path, true);
    }
}
