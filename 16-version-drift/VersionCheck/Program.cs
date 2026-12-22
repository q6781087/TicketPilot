using System.Text;
using System.Text.Json;
using System.Xml.Linq;

Console.OutputEncoding = Encoding.UTF8;

// 用法：
//   dotnet run -- <仓库src目录>            离线体检：只比对仓库内部与基线
//   dotnet run -- <仓库src目录> --online   联网体检：再从 NuGet 拉最新稳定版
var argsList = args.ToList();
var online = argsList.Remove("--online");
var root = argsList.FirstOrDefault() ?? FindRepoSrc();

if (!Directory.Exists(root))
{
    Console.Error.WriteLine($"目录不存在：{root}");
    return 1;
}

var baselinePath = Path.Combine(AppContext.BaseDirectory, "baseline.json");
var baseline = JsonSerializer.Deserialize<Baseline>(
    File.ReadAllText(baselinePath),
    new JsonSerializerOptions { PropertyNameCaseInsensitive = true })!;

var projects = Directory.EnumerateFiles(root, "*.csproj", SearchOption.AllDirectories)
    .OrderBy(p => p)
    .ToList();
var refs = new List<Ref>();
foreach (var csproj in projects)
{
    XDocument doc;
    try { doc = XDocument.Load(csproj); }
    catch (Exception ex) { Console.Error.WriteLine($"跳过 {csproj}: {ex.Message}"); continue; }

    foreach (var pr in doc.Descendants().Where(e => e.Name.LocalName == "PackageReference"))
    {
        var id = (string?)pr.Attribute("Include");
        var ver = (string?)pr.Attribute("Version");
        if (id is null || ver is null) continue;
        refs.Add(new Ref(id, ver, Path.GetRelativePath(root, csproj)));
    }
}

using var http = new HttpClient { Timeout = TimeSpan.FromSeconds(15) };
var latestCache = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

Console.WriteLine($"扫描目录：{root}");
Console.WriteLine($"项目 {projects.Count} 个，包引用 {refs.Count} 条");
Console.WriteLine();
Console.WriteLine($"{"包",-36} {"仓库版本",-22} {"基线",-9} {"NuGet最新",-11} 判定");
Console.WriteLine(new string('-', 110));

foreach (var name in refs.Select(r => r.Id).Distinct(StringComparer.OrdinalIgnoreCase)
             .OrderBy(n => n, StringComparer.OrdinalIgnoreCase))
{
    var mine = refs.Where(r => string.Equals(r.Id, name, StringComparison.OrdinalIgnoreCase)).ToList();
    var versions = mine.Select(r => r.Ver).Distinct().OrderBy(v => v, StringComparer.OrdinalIgnoreCase).ToList();
    var pinned = baseline.Packages.FirstOrDefault(p => string.Equals(p.Id, name, StringComparison.OrdinalIgnoreCase))?.Pinned;

    string? latest = null;
    if (online)
    {
        if (!latestCache.TryGetValue(name, out latest))
        {
            latest = await FetchLatestAsync(http, name);
            latestCache[name] = latest ?? "-";
            latest = latestCache[name];
        }
    }

    var flags = new List<string>();
    if (versions.Count > 1) flags.Add("!!仓库内版本不一致");
    if (pinned is not null && versions.Any(v => v != pinned)) flags.Add($"!=基线{pinned}");
    if (latest is not null && latest != "-" && versions.Any(v => IsOlder(v, latest))) flags.Add($"落后最新{latest}");
    if (flags.Count == 0) flags.Add("OK");

    var verText = string.Join(", ", versions);
    Console.WriteLine($"{name,-36} {verText,-22} {pinned ?? "-",-9} {latest ?? "未查",-11} {string.Join(" / ", flags)}");
}

Console.WriteLine();
Console.WriteLine("版本不一致的文件：");
var any = false;
foreach (var name in refs.Select(r => r.Id).Distinct(StringComparer.OrdinalIgnoreCase))
{
    var versions = refs.Where(r => string.Equals(r.Id, name, StringComparison.OrdinalIgnoreCase))
        .Select(r => r.Ver).Distinct().ToList();
    if (versions.Count < 2) continue;
    any = true;
    foreach (var r in refs.Where(r => string.Equals(r.Id, name, StringComparison.OrdinalIgnoreCase))
                 .OrderBy(r => r.File))
        Console.WriteLine($"  {r.File,-58} {name} {r.Ver}");
}
if (!any) Console.WriteLine("  （无）");

return 0;

// 从 NuGet flat container 取最高稳定版；版本列表已按语义排序，但这里仍用 Version 比较兜底。
static async Task<string?> FetchLatestAsync(HttpClient http, string id)
{
    var url = $"https://api.nuget.org/v3-flatcontainer/{id.ToLowerInvariant()}/index.json";
    try
    {
        var json = await http.GetStringAsync(url);
        using var doc = JsonDocument.Parse(json);
        Version? best = null;
        foreach (var el in doc.RootElement.GetProperty("versions").EnumerateArray())
        {
            var s = el.GetString();
            if (s is null || s.Contains('-')) continue; // 跳过 preview / rc
            if (Version.TryParse(s, out var v) && (best is null || v > best)) best = v;
        }
        return best?.ToString() ?? "-";
    }
    catch (Exception ex)
    {
        Console.Error.WriteLine($"查询 {id} 失败：{ex.Message}");
        return "-";
    }
}

// 字符串比较会把 "1.9.0" 判成大于 "1.10.0"，必须转成 Version 再比。
static bool IsOlder(string a, string b)
{
    if (!Version.TryParse(a, out var va) || !Version.TryParse(b, out var vb)) return false;
    return va < vb;
}

static string FindRepoSrc()
{
    var dir = new DirectoryInfo(AppContext.BaseDirectory);
    while (dir is not null)
    {
        var src = Path.Combine(dir.FullName, "src");
        if (Directory.Exists(src) && Directory.EnumerateFiles(src, "*.slnx").Any()) return src;
        dir = dir.Parent;
    }
    return Directory.GetCurrentDirectory();
}

record Ref(string Id, string Ver, string File);
record Baseline(string CheckedAt, string Description, List<BaselinePkg> Packages);
record BaselinePkg(string Id, string Pinned, string Note);
