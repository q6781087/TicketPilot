using System.Text;

Console.OutputEncoding = Encoding.UTF8;

// 用法：
//   dotnet run --            报告四个缓存区的位置和大小，global-packages 列出最占空间的包
//   dotnet run -- --top 20   把“最占空间的包”改成前 20 名
var topArg = args.ToList();
var topN = 10;
var topIdx = topArg.IndexOf("--top");
if (topIdx >= 0 && topIdx + 1 < topArg.Count && int.TryParse(topArg[topIdx + 1], out var n))
    topN = n;

var home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
var localAppData = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);

// NUGET_PACKAGES 环境变量会覆盖 global-packages 的默认位置；其余三个官方没有环境变量口子。
var globalPkgs = Environment.GetEnvironmentVariable("NUGET_PACKAGES")
                 ?? Path.Combine(home, ".nuget", "packages");
var httpCache = Path.Combine(localAppData, "NuGet", "v3-cache");
var pluginsCache = Path.Combine(localAppData, "NuGet", "plugins-cache");
var temp = Path.Combine(Path.GetTempPath(), "NuGetScratch");

Console.WriteLine("NuGet 缓存体检");
Console.WriteLine(new string('-', 78));

long globalSize = ReportCache("global-packages", globalPkgs, topN, perChild: true);
long httpSize = ReportCache("http-cache", httpCache, topN: 0, perChild: false);
long pluginSize = ReportCache("plugins-cache", pluginsCache, topN: 0, perChild: false);
long tempSize = ReportCache("temp", temp, topN: 0, perChild: false);

Console.WriteLine(new string('-', 78));
Console.WriteLine($"合计约 {Format(globalSize + httpSize + pluginSize + tempSize)}");

Console.WriteLine();
Console.WriteLine("说明：");
Console.WriteLine("- global-packages：解压后的包本体，删了下次还原会重新下载并解压，构建结果不变，只是慢。");
Console.WriteLine("- http-cache / plugins-cache / temp：可以随时清，不影响还原正确性。");
Console.WriteLine("- 全清命令：dotnet nuget locals all --clear");
Console.WriteLine("- 挪盘：用户级 nuget.config 里把 globalPackagesFolder 指到数据盘，见文章正文。");

return 0;

static long ReportCache(string name, string path, int topN, bool perChild)
{
    var exists = Directory.Exists(path);
    Console.WriteLine($"{name,-16} {path}");
    if (!exists)
    {
        Console.WriteLine($"{"".PadLeft(16)}  （不存在，占用 0）");
        return 0;
    }

    var (size, files) = DirSize(path);
    Console.WriteLine($"{"".PadLeft(16)}  {Format(size)}，{files} 个文件");

    if (perChild && size > 0)
    {
        var children = Directory.EnumerateDirectories(path)
            .Select(d => (Dir: d, Size: DirSize(d).size))
            .OrderByDescending(x => x.Size)
            .Take(topN)
            .ToList();
        if (children.Count > 0)
        {
            Console.WriteLine($"{"".PadLeft(16)}  最占空间的 {Math.Min(topN, children.Count)} 项：");
            foreach (var (dir, childSize) in children)
                Console.WriteLine($"{"".PadLeft(20)}{Path.GetFileName(dir),-48}{Format(childSize)}");
        }
    }

    return size;
}

// 只统计文件大小，不跟随符号链接；访问不了的目录按 0 算，不中断整体报告。
static (long size, int files) DirSize(string dir)
{
    long size = 0;
    int files = 0;
    var stack = new Stack<string>();
    stack.Push(dir);
    while (stack.Count > 0)
    {
        var current = stack.Pop();
        IEnumerable<string> subDirs;
        try
        {
            foreach (var f in Directory.EnumerateFiles(current))
            {
                try { size += new FileInfo(f).Length; files++; }
                catch { /* 文件正被占用时跳过 */ }
            }
            subDirs = Directory.EnumerateDirectories(current);
        }
        catch { continue; }

        foreach (var d in subDirs) stack.Push(d);
    }
    return (size, files);
}

static string Format(long bytes) => bytes switch
{
    >= 1L << 30 => $"{bytes / 1024.0 / 1024 / 1024:F2} GB",
    >= 1L << 20 => $"{bytes / 1024.0 / 1024:F1} MB",
    >= 1L << 10 => $"{bytes / 1024.0:F1} KB",
    _ => $"{bytes} B"
};
