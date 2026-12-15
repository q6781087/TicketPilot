using System.Text.RegularExpressions;

namespace ScanAsset;

// 示例站点 origin 应改成你自己的配置值；不要接受任意二维码 URL。
public static partial class QrPayload
{
    private const string AllowedHost = "ticketpilot.example.com";
    private const string AllowedPath = "/scan";

    public static string ParseAssetId(string raw)
    {
        var text = raw.Trim();
        if (BareId().IsMatch(text))
            return text.ToUpperInvariant();

        if (!Uri.TryCreate(text, UriKind.Absolute, out var uri)
            || uri.Scheme != Uri.UriSchemeHttps
            || !uri.IsDefaultPort
            || !string.IsNullOrEmpty(uri.UserInfo)
            || !string.IsNullOrEmpty(uri.Fragment)
            || !string.Equals(uri.Host, AllowedHost, StringComparison.OrdinalIgnoreCase)
            || !string.Equals(uri.AbsolutePath, AllowedPath, StringComparison.OrdinalIgnoreCase))
        {
            throw new ArgumentException("二维码不在允许的站点白名单内。", nameof(raw));
        }

        var values = Query(uri.Query).ToArray();
        if (values.Length != 1 || !string.Equals(values[0].Key, "asset", StringComparison.Ordinal))
            throw new ArgumentException("扫码链接必须且只能包含一个 asset 参数。", nameof(raw));

        var assetId = values[0].Value.ToUpperInvariant();
        if (!BareId().IsMatch(assetId))
            throw new ArgumentException("资产编号格式不正确。", nameof(raw));

        return assetId;
    }

    private static IEnumerable<(string Key, string Value)> Query(string query) =>
        query.TrimStart('?').Split('&', StringSplitOptions.RemoveEmptyEntries)
            .Select(part => part.Split('=', 2))
            .Select(pair => (
                Uri.UnescapeDataString(pair[0]),
                pair.Length == 2 ? Uri.UnescapeDataString(pair[1]) : ""));

    [GeneratedRegex(@"^TP-\d{4}$", RegexOptions.CultureInvariant)]
    private static partial Regex BareId();
}
