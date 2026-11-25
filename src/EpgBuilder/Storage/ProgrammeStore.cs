using Microsoft.Data.Sqlite;

namespace EpgBuilder.Storage;

public readonly record struct StoredProgramme(long Start, long Stop, string Body);

/// <summary>
/// SQLite store of programmes per logical channel. Every run replaces the future from the primary source,
/// fills gaps from secondary sources and keeps the past, so history builds up to <c>PastDays</c>.
/// </summary>
public sealed class ProgrammeStore : IDisposable
{
    private readonly SqliteConnection _db;

    public ProgrammeStore(string path)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(path))!);
        _db = new SqliteConnection($"Data Source={path};Pooling=False");
        _db.Open();
        Exec("PRAGMA auto_vacuum=INCREMENTAL;");
        Exec("""
            PRAGMA journal_mode=WAL;
            PRAGMA synchronous=NORMAL;
            PRAGMA temp_store=FILE;
            CREATE TABLE IF NOT EXISTS programmes(
                chan  TEXT    NOT NULL,
                start INTEGER NOT NULL,
                stop  INTEGER NOT NULL,
                src   TEXT    NOT NULL,
                body  TEXT    NOT NULL,
                PRIMARY KEY(chan, start)) WITHOUT ROWID;
            DROP TABLE IF EXISTS incoming;
            CREATE TABLE incoming(
                chan  TEXT    NOT NULL,
                rank  INTEGER NOT NULL,
                start INTEGER NOT NULL,
                stop  INTEGER NOT NULL,
                src   TEXT    NOT NULL,
                body  TEXT    NOT NULL);
            """);
    }

    /// <summary>Bulk writer for the programmes read in this run. Rank 0 = primary source, 1.. = gap fillers.</summary>
    public sealed class IncomingWriter : IDisposable
    {
        private readonly SqliteTransaction _tx;
        private readonly SqliteCommand _cmd;
        private readonly SqliteParameter _chan, _rank, _start, _stop, _src, _body;

        internal IncomingWriter(SqliteConnection db)
        {
            _tx = db.BeginTransaction();
            _cmd = db.CreateCommand();
            _cmd.Transaction = _tx;
            _cmd.CommandText = "INSERT INTO incoming(chan, rank, start, stop, src, body) VALUES($c,$r,$s,$e,$src,$b)";
            _chan = _cmd.Parameters.Add("$c", SqliteType.Text);
            _rank = _cmd.Parameters.Add("$r", SqliteType.Integer);
            _start = _cmd.Parameters.Add("$s", SqliteType.Integer);
            _stop = _cmd.Parameters.Add("$e", SqliteType.Integer);
            _src = _cmd.Parameters.Add("$src", SqliteType.Text);
            _body = _cmd.Parameters.Add("$b", SqliteType.Text);
            _cmd.Prepare();
        }

        public void Add(string chan, int rank, long start, long stop, string src, string body)
        {
            _chan.Value = chan; _rank.Value = rank; _start.Value = start; _stop.Value = stop; _src.Value = src; _body.Value = body;
            _cmd.ExecuteNonQuery();
        }

        public void Dispose()
        {
            _tx.Commit();
            _cmd.Dispose();
            _tx.Dispose();
        }
    }

    public IncomingWriter BeginIncoming() => new(_db);

    /// <summary>Merges this run's programmes into the history. Returns (channels updated, programmes written).</summary>
    public (int Channels, int Programmes) MergeIncoming()
    {
        Exec("CREATE INDEX IF NOT EXISTS ix_incoming ON incoming(chan, rank, start);");
        using var tx = _db.BeginTransaction();

        using var del = Cmd(tx, "DELETE FROM programmes WHERE chan=$c AND start>=$s", "$c", "$s");
        using var ins = Cmd(tx, "INSERT OR REPLACE INTO programmes(chan,start,stop,src,body) VALUES($c,$s,$e,$src,$b)", "$c", "$s", "$e", "$src", "$b");
        using var insIgnore = Cmd(tx, "INSERT OR IGNORE INTO programmes(chan,start,stop,src,body) VALUES($c,$s,$e,$src,$b)", "$c", "$s", "$e", "$src", "$b");
        using var existing = Cmd(tx, "SELECT start, stop FROM programmes WHERE chan=$c AND stop>$s AND start<$e", "$c", "$s", "$e");

        using var read = _db.CreateCommand();
        read.Transaction = tx;
        read.CommandText = "SELECT chan, rank, start, stop, src, body FROM incoming ORDER BY chan, rank, start";

        var channels = 0;
        var written = 0;
        var rows = new List<Row>();
        string? current = null;

        void Flush()
        {
            if (current is null || rows.Count == 0) return;
            channels++;
            written += MergeChannel(current, rows, del, ins, insIgnore, existing);
            rows.Clear();
        }

        using (var r = read.ExecuteReader())
        {
            while (r.Read())
            {
                var chan = r.GetString(0);
                if (chan != current) { Flush(); current = chan; }
                rows.Add(new Row(r.GetInt32(1), r.GetInt64(2), r.GetInt64(3), r.GetString(4), r.GetString(5)));
            }
        }
        Flush();
        tx.Commit();
        Exec("DELETE FROM incoming;");
        return (channels, written);
    }

    private readonly record struct Row(int Rank, long Start, long Stop, string Src, string Body);

    private static int MergeChannel(string chan, List<Row> rows, SqliteCommand del, SqliteCommand ins,
        SqliteCommand insIgnore, SqliteCommand existing)
    {
        var written = 0;
        var accepted = new List<(long Start, long Stop)>();

        // Fix missing/invalid stop times per source (use next start within the same rank).
        for (var i = 0; i < rows.Count; i++)
        {
            var row = rows[i];
            if (row.Stop > row.Start) continue;
            var next = i + 1 < rows.Count && rows[i + 1].Rank == row.Rank ? rows[i + 1].Start : row.Start + 1800;
            rows[i] = row with { Stop = next > row.Start ? next : row.Start + 1800 };
        }

        var primary = rows.Where(r => r.Rank == 0).ToList();
        if (primary.Count > 0)
        {
            var from = primary.Min(r => r.Start);
            Run(del, chan, from);
            long lastStart = long.MinValue;
            foreach (var p in primary)
            {
                if (p.Start == lastStart) continue;
                lastStart = p.Start;
                Run(ins, chan, p.Start, p.Stop, p.Src, p.Body);
                accepted.Add((p.Start, p.Stop));
                written++;
            }
        }

        var fills = rows.Where(r => r.Rank > 0).ToList();
        if (fills.Count > 0)
        {
            // also respect what is already stored (history from earlier runs)
            existing.Parameters["$c"].Value = chan;
            existing.Parameters["$s"].Value = fills.Min(f => f.Start);
            existing.Parameters["$e"].Value = fills.Max(f => f.Stop);
            using (var r = existing.ExecuteReader())
                while (r.Read()) accepted.Add((r.GetInt64(0), r.GetInt64(1)));

            foreach (var f in fills)
            {
                var overlaps = false;
                foreach (var a in accepted)
                    if (f.Start < a.Stop && f.Stop > a.Start) { overlaps = true; break; }
                if (overlaps) continue;
                written += Run(insIgnore, chan, f.Start, f.Stop, f.Src, f.Body);
                accepted.Add((f.Start, f.Stop));
            }
        }
        return written;
    }

    /// <summary>Deletes programmes that ended before <paramref name="before"/>, and channels no longer in use.</summary>
    public int Purge(long before, IReadOnlySet<string> activeChannels)
    {
        int removed;
        using (var cmd = _db.CreateCommand())
        {
            cmd.CommandText = "DELETE FROM programmes WHERE stop < $t";
            cmd.Parameters.AddWithValue("$t", before);
            removed = cmd.ExecuteNonQuery();
        }

        var stale = new List<string>();
        using (var cmd = _db.CreateCommand())
        {
            cmd.CommandText = "SELECT DISTINCT chan FROM programmes";
            using var r = cmd.ExecuteReader();
            while (r.Read())
            {
                var c = r.GetString(0);
                if (!activeChannels.Contains(c)) stale.Add(c);
            }
        }
        if (stale.Count > 0)
        {
            using var tx = _db.BeginTransaction();
            using var del = Cmd(tx, "DELETE FROM programmes WHERE chan=$c", "$c");
            foreach (var c in stale) removed += Run(del, c);
            tx.Commit();
        }
        Exec("PRAGMA incremental_vacuum;");
        return removed;
    }

    public IEnumerable<StoredProgramme> Read(string chan, long from, long to)
    {
        using var cmd = _db.CreateCommand();
        cmd.CommandText = "SELECT start, stop, body FROM programmes WHERE chan=$c AND stop>$f AND start<$t ORDER BY start";
        cmd.Parameters.AddWithValue("$c", chan);
        cmd.Parameters.AddWithValue("$f", from);
        cmd.Parameters.AddWithValue("$t", to);
        using var r = cmd.ExecuteReader();
        long lastStop = long.MinValue;
        while (r.Read())
        {
            var p = new StoredProgramme(r.GetInt64(0), r.GetInt64(1), r.GetString(2));
            if (p.Start < lastStop) continue; // never emit overlapping programmes
            lastStop = p.Stop;
            yield return p;
        }
    }

    private SqliteCommand Cmd(SqliteTransaction tx, string sql, params string[] parameters)
    {
        var cmd = _db.CreateCommand();
        cmd.Transaction = tx;
        cmd.CommandText = sql;
        foreach (var p in parameters) cmd.Parameters.Add(new SqliteParameter(p, null));
        cmd.Prepare();
        return cmd;
    }

    private static int Run(SqliteCommand cmd, params object[] values)
    {
        for (var i = 0; i < values.Length; i++) cmd.Parameters[i].Value = values[i];
        return cmd.ExecuteNonQuery();
    }

    private void Exec(string sql)
    {
        using var cmd = _db.CreateCommand();
        cmd.CommandText = sql;
        cmd.ExecuteNonQuery();
    }

    public void Dispose() => _db.Dispose();
}
