using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace CallTrace;

public sealed partial class TraceWriter
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase
    };

    private readonly string _path;
    private readonly SemaphoreSlim _gate = new(1, 1);

    public TraceWriter(string path)
    {
        _path = path;
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
    }

    public async Task AppendAsync(CallTrace trace)
    {
        var line = JsonSerializer.Serialize(trace, JsonOptions);
        await _gate.WaitAsync();
        try
        {
            await File.AppendAllTextAsync(_path, line + Environment.NewLine, Encoding.UTF8);
        }
        finally
        {
            _gate.Release();
        }
    }

    public static string Hash(string text) =>
        Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(text)))[..16];

    public static string Redact(string? message)
    {
        if (string.IsNullOrWhiteSpace(message)) return "";
        var text = message.Length > 200 ? message[..200] : message;
        text = ApiKeyPattern().Replace(text, "$1[REDACTED]");
        return text.Replace("\r", " ").Replace("\n", " ");
    }

    [GeneratedRegex(@"(Bearer\s+|[?&](?:key|token)=)([^\s&]+)", RegexOptions.IgnoreCase)]
    private static partial Regex ApiKeyPattern();
}
