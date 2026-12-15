using System.Text.Json;
using Microsoft.Data.Sqlite;

namespace ApprovalPage.Services;

/// <summary>草稿状态：草稿 -> 已确认 -> （可撤回）-> 草稿</summary>
public enum DraftStatus
{
    Draft,
    Confirmed,
    Withdrawn
}

/// <summary>一条工单草稿。record 便于用 with 做值拷贝。</summary>
public sealed record WorkOrderDraft(
    string No,
    string Equipment,
    string Fault,
    string Line,
    string Owner,
    string Suggestion);

/// <summary>草稿 + 快照 + 审计轨迹。快照是确认那一刻的独立副本。</summary>
public sealed class DraftEntry
{
    public required WorkOrderDraft Current { get; set; }
    public WorkOrderDraft? Snapshot { get; set; }
    public DraftStatus Status { get; set; } = DraftStatus.Draft;
    public int Version { get; set; } = 1;
    public DateTimeOffset? ConfirmedAt { get; set; }
    public IList<string> History { get; } = [];
}

/// <summary>
/// 草稿仓库。SQLite 持久化：进程重启后草稿、快照、轨迹都还在。
/// Scoped：每个 SignalR 电路一份实例，但共用同一个数据库文件。
/// 所有变更都经过这里并落在库里，页面不直接改草稿。
/// </summary>
public sealed class DraftStore
{
    private readonly string _dataSource;

    public DraftStore(string? dataSource = null)
    {
        _dataSource = dataSource ?? Path.Combine(
            Directory.GetCurrentDirectory(), "App_Data", "drafts.db");
        Initialize();
    }

    private SqliteConnection Open()
    {
        var conn = new SqliteConnection($"Data Source={_dataSource}");
        conn.Open();
        using var pragma = conn.CreateCommand();
        pragma.CommandText = "PRAGMA busy_timeout=5000; PRAGMA journal_mode=WAL;";
        pragma.ExecuteNonQuery();
        return conn;
    }

    private void Initialize()
    {
        var dir = Path.GetDirectoryName(_dataSource);
        if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);

        using var conn = Open();
        using (var cmd = conn.CreateCommand())
        {
            cmd.CommandText = """
                CREATE TABLE IF NOT EXISTS Drafts (
                    No           TEXT PRIMARY KEY,
                    Equipment    TEXT NOT NULL,
                    Fault        TEXT NOT NULL,
                    Line         TEXT NOT NULL,
                    Owner        TEXT NOT NULL,
                    Suggestion   TEXT NOT NULL,
                    Status       INTEGER NOT NULL,
                    Version      INTEGER NOT NULL,
                    ConfirmedAt  TEXT NULL,
                    SnapshotJson TEXT NULL
                );
                CREATE TABLE IF NOT EXISTS DraftHistory (
                    Id      INTEGER PRIMARY KEY AUTOINCREMENT,
                    DraftNo TEXT NOT NULL,
                    Text    TEXT NOT NULL,
                    At      TEXT NOT NULL
                );
                """;
            cmd.ExecuteNonQuery();
        }

        using (var cmd = conn.CreateCommand())
        {
            cmd.CommandText = "SELECT COUNT(*) FROM Drafts";
            var count = Convert.ToInt32(cmd.ExecuteScalar());
            if (count == 0) Seed(conn);
        }
    }

    /// <summary>首次启动灌入虚构数据，覆盖三种状态，便于后续篇目直接展示。</summary>
    private static void Seed(SqliteConnection conn)
    {
        var seeds = new (WorkOrderDraft draft, DraftStatus status, string? confirmedAt)[]
        {
            (new("WO-2601", "螺杆空压机", "压力上不去，已换滤芯", "3号线", "老张", "先查进气阀"), DraftStatus.Draft, null),
            (new("WO-2599", "卧式注塑机", "合模机构异响", "5号线", "李工", "检查液压油"), DraftStatus.Draft, null),
            (new("WO-2598", "冷冻式干燥机", "电机温度偏高", "3号线", "王工", "清理散热器"), DraftStatus.Draft, null),
            (new("WO-2597", "数控车床", "主轴抖动", "2号线", "", "待补充负责人"), DraftStatus.Draft, null),
            // 一条已提交：带快照和确认时间
            (new("WO-2596", "液压折弯机", "油缸漏油", "4号线", "赵工", "换密封圈"), DraftStatus.Confirmed, "2026-12-04T09:20:00+08:00"),
            // 一条已撤回：快照已清空
            (new("WO-2595", "输送带", "跑偏", "1号线", "孙工", "调张紧轮"), DraftStatus.Withdrawn, null)
        };

        foreach (var (draft, status, confirmedAt) in seeds)
        {
            using var tx = conn.BeginTransaction();
            using (var cmd = conn.CreateCommand())
            {
                cmd.Transaction = tx;
                cmd.CommandText = """
                    INSERT INTO Drafts
                        (No, Equipment, Fault, Line, Owner, Suggestion, Status, Version, ConfirmedAt, SnapshotJson)
                    VALUES
                        ($no, $eq, $fault, $line, $owner, $sugg, $status, $ver, $confirmed, $snap)
                    """;
                cmd.Parameters.AddWithValue("$no", draft.No);
                cmd.Parameters.AddWithValue("$eq", draft.Equipment);
                cmd.Parameters.AddWithValue("$fault", draft.Fault);
                cmd.Parameters.AddWithValue("$line", draft.Line);
                cmd.Parameters.AddWithValue("$owner", draft.Owner);
                cmd.Parameters.AddWithValue("$sugg", draft.Suggestion);
                cmd.Parameters.AddWithValue("$status", (int)status);
                cmd.Parameters.AddWithValue("$ver", 1);
                cmd.Parameters.AddWithValue("$confirmed", (object?)confirmedAt ?? DBNull.Value);
                // 已提交的那条带一份快照，模拟"确认那一刻"的副本
                cmd.Parameters.AddWithValue("$snap",
                    status == DraftStatus.Confirmed
                        ? JsonSerializer.Serialize(draft)
                        : DBNull.Value);
                cmd.ExecuteNonQuery();
            }
            AppendHistory(conn, tx, draft.No, "v1 智能体生成草稿");
            if (status == DraftStatus.Confirmed)
                AppendHistory(conn, tx, draft.No, "确认提交 09:20:00（已存快照）");
            if (status == DraftStatus.Withdrawn)
                AppendHistory(conn, tx, draft.No, "v2 撤回，已恢复快照");
            tx.Commit();
        }
    }

    public IReadOnlyCollection<DraftEntry> All
    {
        get
        {
            using var conn = Open();
            var entries = new List<DraftEntry>();
            using (var cmd = conn.CreateCommand())
            {
                cmd.CommandText = "SELECT No, Equipment, Fault, Line, Owner, Suggestion, Status, Version, ConfirmedAt, SnapshotJson FROM Drafts ORDER BY No";
                using var reader = cmd.ExecuteReader();
                while (reader.Read()) entries.Add(ReadEntry(reader));
            }
            foreach (var entry in entries)
                foreach (var line in ReadHistory(conn, entry.Current.No))
                    entry.History.Add(line);
            return entries;
        }
    }

    public DraftEntry? Get(string no)
    {
        using var conn = Open();
        var entry = ReadCore(conn, no);
        if (entry is null) return null;
        foreach (var line in ReadHistory(conn, no)) entry.History.Add(line);
        return entry;
    }

    private static DraftEntry? ReadCore(SqliteConnection conn, string no)
    {
        using var cmd = conn.CreateCommand();
        cmd.CommandText = "SELECT No, Equipment, Fault, Line, Owner, Suggestion, Status, Version, ConfirmedAt, SnapshotJson FROM Drafts WHERE No=$no";
        cmd.Parameters.AddWithValue("$no", no);
        using var reader = cmd.ExecuteReader();
        return reader.Read() ? ReadEntry(reader) : null;
    }

    private static DraftEntry ReadEntry(SqliteDataReader r)
    {
        var draft = new WorkOrderDraft(
            r.GetString(0), r.GetString(1), r.GetString(2),
            r.GetString(3), r.GetString(4), r.GetString(5));
        DateTimeOffset? confirmedAt = r.IsDBNull(8)
            ? null
            : DateTimeOffset.Parse(r.GetString(8));
        var snapshotJson = r.IsDBNull(9) ? null : r.GetString(9);
        return new DraftEntry
        {
            Current = draft,
            Status = (DraftStatus)r.GetInt32(6),
            Version = r.GetInt32(7),
            ConfirmedAt = confirmedAt,
            Snapshot = snapshotJson is null
                ? null
                : JsonSerializer.Deserialize<WorkOrderDraft>(snapshotJson)
        };
    }

    private static IReadOnlyList<string> ReadHistory(SqliteConnection conn, string no)
    {
        var lines = new List<string>();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = "SELECT Text FROM DraftHistory WHERE DraftNo=$no ORDER BY Id";
        cmd.Parameters.AddWithValue("$no", no);
        using var reader = cmd.ExecuteReader();
        while (reader.Read()) lines.Add(reader.GetString(0));
        return lines;
    }

    private static void AppendHistory(SqliteConnection conn, SqliteTransaction tx, string no, string text)
    {
        using var cmd = conn.CreateCommand();
        cmd.Transaction = tx;
        cmd.CommandText = "INSERT INTO DraftHistory (DraftNo, Text, At) VALUES ($no, $text, $at)";
        cmd.Parameters.AddWithValue("$no", no);
        cmd.Parameters.AddWithValue("$text", text);
        cmd.Parameters.AddWithValue("$at", DateTimeOffset.Now.ToString("O"));
        cmd.ExecuteNonQuery();
    }

    /// <summary>
    /// 新增一条草稿。编号已存在则返回 false，不覆盖。
    /// 智能体的输出（拍照、语音、一句话）都从这里进，状态一律是 Draft。
    /// </summary>
    public bool Add(WorkOrderDraft draft)
    {
        if (string.IsNullOrWhiteSpace(draft.No)) return false;

        using var conn = Open();
        using var tx = conn.BeginTransaction();
        using (var cmd = conn.CreateCommand())
        {
            cmd.Transaction = tx;
            cmd.CommandText = """
                INSERT INTO Drafts
                    (No, Equipment, Fault, Line, Owner, Suggestion, Status, Version, ConfirmedAt, SnapshotJson)
                VALUES
                    ($no, $equip, $fault, $line, $owner, $sugg, $status, 1, NULL, NULL)
                """;
            cmd.Parameters.AddWithValue("$no", draft.No);
            cmd.Parameters.AddWithValue("$equip", draft.Equipment);
            cmd.Parameters.AddWithValue("$fault", draft.Fault);
            cmd.Parameters.AddWithValue("$line", draft.Line);
            cmd.Parameters.AddWithValue("$owner", draft.Owner);
            cmd.Parameters.AddWithValue("$sugg", draft.Suggestion);
            cmd.Parameters.AddWithValue("$status", (int)DraftStatus.Draft);
            try
            {
                cmd.ExecuteNonQuery();
            }
            catch (SqliteException ex) when (ex.SqliteErrorCode == 19)  // UNIQUE 冲突
            {
                return false;
            }
        }
        AppendHistory(conn, tx, draft.No, $"v1 草稿创建 {DateTimeOffset.Now:HH:mm:ss}");
        tx.Commit();
        return true;
    }

    /// <summary>人工编辑。只有草稿态能改，已确认的锁定。</summary>
    public bool Update(string no, WorkOrderDraft edited)
    {
        using var conn = Open();
        using var tx = conn.BeginTransaction();
        var entry = ReadCore(conn, no);
        if (entry is null || entry.Status != DraftStatus.Draft) return false;

        var next = edited with { No = no };   // 编号不允许改
        var version = entry.Version + 1;
        using (var cmd = conn.CreateCommand())
        {
            cmd.Transaction = tx;
            cmd.CommandText = """
                UPDATE Drafts SET Owner=$owner, Suggestion=$sugg, Version=$ver WHERE No=$no
                """;
            cmd.Parameters.AddWithValue("$owner", next.Owner);
            cmd.Parameters.AddWithValue("$sugg", next.Suggestion);
            cmd.Parameters.AddWithValue("$ver", version);
            cmd.Parameters.AddWithValue("$no", no);
            cmd.ExecuteNonQuery();
        }
        AppendHistory(conn, tx, no, $"v{version} 人工编辑 {DateTimeOffset.Now:HH:mm:ss}");
        tx.Commit();
        return true;
    }

    /// <summary>
    /// 人工确认。关键：先把当前值序列化进快照列，再切状态。
    /// 快照是 JSON 字符串，和当前值彼此独立。
    /// </summary>
    public bool Confirm(string no)
    {
        using var conn = Open();
        using var tx = conn.BeginTransaction();
        var entry = ReadCore(conn, no);
        if (entry is null || entry.Status != DraftStatus.Draft) return false;
        if (string.IsNullOrWhiteSpace(entry.Current.Owner)) return false;  // 必填校验

        var at = DateTimeOffset.Now;
        using (var cmd = conn.CreateCommand())
        {
            cmd.Transaction = tx;
            cmd.CommandText = """
                UPDATE Drafts
                   SET Status=$status, ConfirmedAt=$at, SnapshotJson=$snap
                 WHERE No=$no
                """;
            cmd.Parameters.AddWithValue("$status", (int)DraftStatus.Confirmed);
            cmd.Parameters.AddWithValue("$at", at.ToString("O"));
            cmd.Parameters.AddWithValue("$snap", JsonSerializer.Serialize(entry.Current));
            cmd.Parameters.AddWithValue("$no", no);
            cmd.ExecuteNonQuery();
        }
        AppendHistory(conn, tx, no, $"确认提交 {at:HH:mm:ss}（已存快照）");
        tx.Commit();
        return true;
    }

    /// <summary>撤回：从快照列反序列化恢复内容，回到草稿态。已确认之外不能撤。</summary>
    public bool Withdraw(string no)
    {
        using var conn = Open();
        using var tx = conn.BeginTransaction();
        var entry = ReadCore(conn, no);
        if (entry is null || entry.Status != DraftStatus.Confirmed) return false;
        if (entry.Snapshot is null) return false;

        var version = entry.Version + 1;
        using (var cmd = conn.CreateCommand())
        {
            cmd.Transaction = tx;
            cmd.CommandText = """
                UPDATE Drafts
                   SET Owner=$owner, Suggestion=$sugg, Status=$status,
                       SnapshotJson=NULL, ConfirmedAt=NULL, Version=$ver
                 WHERE No=$no
                """;
            cmd.Parameters.AddWithValue("$owner", entry.Snapshot.Owner);
            cmd.Parameters.AddWithValue("$sugg", entry.Snapshot.Suggestion);
            cmd.Parameters.AddWithValue("$status", (int)DraftStatus.Withdrawn);
            cmd.Parameters.AddWithValue("$ver", version);
            cmd.Parameters.AddWithValue("$no", no);
            cmd.ExecuteNonQuery();
        }
        AppendHistory(conn, tx, no, $"v{version} 撤回，已恢复快照 {DateTimeOffset.Now:HH:mm:ss}");
        tx.Commit();
        return true;
    }

    /// <summary>撤回后再编辑，重新进入草稿态。</summary>
    public bool Reopen(string no)
    {
        using var conn = Open();
        using var tx = conn.BeginTransaction();
        var entry = ReadCore(conn, no);
        if (entry is null || entry.Status != DraftStatus.Withdrawn) return false;

        using (var cmd = conn.CreateCommand())
        {
            cmd.Transaction = tx;
            cmd.CommandText = "UPDATE Drafts SET Status=$status WHERE No=$no";
            cmd.Parameters.AddWithValue("$status", (int)DraftStatus.Draft);
            cmd.Parameters.AddWithValue("$no", no);
            cmd.ExecuteNonQuery();
        }
        AppendHistory(conn, tx, no, $"重新打开 {DateTimeOffset.Now:HH:mm:ss}");
        tx.Commit();
        return true;
    }
}
