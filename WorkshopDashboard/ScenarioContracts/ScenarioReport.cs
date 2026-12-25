namespace ScenarioContracts;

/// <summary>结构化结果块类型：控制台与网页共用同一份产出。</summary>
public enum BlockKind
{
    /// <summary>普通一行文本。</summary>
    Text,
    /// <summary>键值对（左侧标签，右侧值），网页渲染成卡片。</summary>
    Kv,
    /// <summary>表格（表头 + 行）。</summary>
    Table,
    /// <summary>带语义色的标签（放行/拦截/成功/失败等）。</summary>
    Badge,
    /// <summary>提示条（踩坑、结论）。</summary>
    Callout,
}

/// <summary>语义色：ok / warn / danger / info / neutral。</summary>
public sealed record ReportBlock(
    BlockKind Kind,
    string? Text = null,
    string? Label = null,
    string? Value = null,
    string? Tone = null,
    string[]? Columns = null,
    string[][]? Rows = null);

public sealed record ReportSection(string Title, IReadOnlyList<ReportBlock> Blocks);

/// <summary>一次场景运行的完整结果，可直接序列化给网页。</summary>
public sealed class ScenarioReport
{
    public required string Episode { get; init; }
    public required string Title { get; init; }
    public required string Subtitle { get; init; }
    public required string Mode { get; init; }
    public long ElapsedMs { get; set; }
    public string? Error { get; set; }
    public List<ReportSection> Sections { get; } = [];
}

/// <summary>各篇 Runner 统一往这里写结构化结果。</summary>
public sealed class ReportSink
{
    private readonly List<ReportBlock> _current = [];
    private string _sectionTitle = "概览";

    public ScenarioReport Report { get; }

    public ReportSink(string episode, string title, string subtitle, string mode)
    {
        Report = new ScenarioReport
        {
            Episode = episode,
            Title = title,
            Subtitle = subtitle,
            Mode = mode,
        };
    }

    public void Section(string title)
    {
        Flush();
        _sectionTitle = title;
    }

    public void Text(string text, string? tone = null) =>
        _current.Add(new ReportBlock(BlockKind.Text, Text: text, Tone: tone));

    public void Kv(string label, string value, string? tone = null) =>
        _current.Add(new ReportBlock(BlockKind.Kv, Label: label, Value: value, Tone: tone));

    public void Table(string[] columns, string[][] rows) =>
        _current.Add(new ReportBlock(BlockKind.Table, Columns: columns, Rows: rows));

    public void Badge(string text, string? tone = null) =>
        _current.Add(new ReportBlock(BlockKind.Badge, Text: text, Tone: tone));

    public void Callout(string text, string? tone = null) =>
        _current.Add(new ReportBlock(BlockKind.Callout, Text: text, Tone: tone));

    private void Flush()
    {
        if (_current.Count == 0) return;
        Report.Sections.Add(new ReportSection(_sectionTitle, _current.ToArray()));
        _current.Clear();
    }

    public ScenarioReport Build()
    {
        Flush();
        return Report;
    }

    public static ReportSink For(string episode, string title, string subtitle, bool useMock) =>
        new(episode, title, subtitle, useMock ? "mock 对照" : "真实 AI");
}
