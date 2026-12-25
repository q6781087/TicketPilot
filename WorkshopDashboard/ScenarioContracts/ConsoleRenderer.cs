namespace ScenarioContracts;

/// <summary>把结构化结果渲染回控制台，保持各篇原有的命令行观感。</summary>
public static class ConsoleRenderer
{
    public static void Write(ScenarioReport report)
    {
        Console.OutputEncoding = System.Text.Encoding.UTF8;
        foreach (var section in report.Sections)
        {
            Console.WriteLine();
            Console.WriteLine("============================================================");
            Console.WriteLine($" {section.Title}");
            Console.WriteLine("============================================================");
            foreach (var b in section.Blocks)
            {
                switch (b.Kind)
                {
                    case BlockKind.Text:
                    case BlockKind.Badge:
                    case BlockKind.Callout:
                        Console.WriteLine($"  {b.Text}");
                        break;
                    case BlockKind.Kv:
                        Console.WriteLine($"  {b.Label}：{b.Value}");
                        break;
                    case BlockKind.Table when b.Columns is not null && b.Rows is not null:
                        Console.WriteLine("  " + string.Join(" | ", b.Columns));
                        foreach (var row in b.Rows)
                            Console.WriteLine("  " + string.Join(" | ", row));
                        break;
                }
            }
        }
    }
}
