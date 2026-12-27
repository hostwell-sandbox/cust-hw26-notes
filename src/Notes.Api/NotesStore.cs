using Microsoft.Data.SqlClient;

namespace Notes.Api;

public record Note(int Id, string Text, DateTime CreatedUtc);

/// <summary>
/// Stores notes in Azure SQL when SQL_CONNECTION is set, otherwise in memory (local runs + tests).
/// The app signs in to SQL with its user-assigned MANAGED IDENTITY: there is no password anywhere.
/// The free-offer database auto-pauses after 15 minutes idle; the first query after a pause
/// waits while it resumes, so connections use SqlClient's built-in retry logic.
/// </summary>
public sealed class NotesStore
{
    private readonly string? _cs;
    private readonly ILogger<NotesStore> _log;
    private readonly SemaphoreSlim _schemaLock = new(1, 1);
    private bool _schemaReady;
    private readonly List<Note> _memory = new();
    private readonly SqlRetryLogicBaseProvider _retry;

    public bool UsesSql => !string.IsNullOrWhiteSpace(_cs);

    public NotesStore(IConfiguration config, ILogger<NotesStore> log)
    {
        _cs = config["SQL_CONNECTION"];
        _log = log;
        _retry = SqlConfigurableRetryFactory.CreateExponentialRetryProvider(new SqlRetryLogicOption
        {
            NumberOfTries = 6,
            DeltaTime = TimeSpan.FromSeconds(5),
            MaxTimeInterval = TimeSpan.FromSeconds(30),
            // 40613 = database unavailable (e.g. resuming from auto-pause); 40501/49918 = busy/throttled
            TransientErrors = new[] { 40613, 40501, 40197, 49918, 49919, 49920, 4060, 4221, 10928, 10929 }
        });
    }

    private async Task<SqlConnection> OpenAsync(CancellationToken ct)
    {
        var conn = new SqlConnection(_cs) { RetryLogicProvider = _retry };
        await conn.OpenAsync(ct);
        return conn;
    }

    private async Task EnsureSchemaAsync(CancellationToken ct)
    {
        if (_schemaReady) return;
        await _schemaLock.WaitAsync(ct);
        try
        {
            if (_schemaReady) return;
            await using var conn = await OpenAsync(ct);
            // Idempotent "migration": safe to run on every start and from both slots.
            // Real apps: additive (expand) changes first, destructive (contract) changes a release later,
            // because during a slot swap old and new code briefly share one database.
            const string sql = """
                IF OBJECT_ID(N'dbo.Notes', N'U') IS NULL
                CREATE TABLE dbo.Notes (
                    Id INT IDENTITY(1,1) PRIMARY KEY,
                    Text NVARCHAR(500) NOT NULL,
                    CreatedUtc DATETIME2 NOT NULL CONSTRAINT DF_Notes_Created DEFAULT SYSUTCDATETIME()
                );
                """;
            await using var cmd = new SqlCommand(sql, conn) { RetryLogicProvider = _retry };
            await cmd.ExecuteNonQueryAsync(ct);
            _schemaReady = true;
            _log.LogInformation("Notes schema ready");
        }
        finally { _schemaLock.Release(); }
    }

    public async Task<long> PingAsync(CancellationToken ct)
    {
        var sw = System.Diagnostics.Stopwatch.StartNew();
        if (!UsesSql) return 0;
        await using var conn = await OpenAsync(ct);
        await using var cmd = new SqlCommand("SELECT 1", conn) { RetryLogicProvider = _retry };
        await cmd.ExecuteScalarAsync(ct);
        return sw.ElapsedMilliseconds;
    }

    public async Task<IReadOnlyList<Note>> ListAsync(CancellationToken ct)
    {
        if (!UsesSql) lock (_memory) return _memory.OrderByDescending(n => n.Id).Take(50).ToList();

        await EnsureSchemaAsync(ct);
        await using var conn = await OpenAsync(ct);
        await using var cmd = new SqlCommand(
            "SELECT TOP (50) Id, Text, CreatedUtc FROM dbo.Notes ORDER BY Id DESC", conn) { RetryLogicProvider = _retry };
        await using var r = await cmd.ExecuteReaderAsync(ct);
        var list = new List<Note>();
        while (await r.ReadAsync(ct)) list.Add(new Note(r.GetInt32(0), r.GetString(1), r.GetDateTime(2)));
        return list;
    }

    public async Task<Note> AddAsync(string text, CancellationToken ct)
    {
        if (!UsesSql)
        {
            lock (_memory)
            {
                var n = new Note(_memory.Count + 1, text, DateTime.UtcNow);
                _memory.Add(n);
                return n;
            }
        }

        await EnsureSchemaAsync(ct);
        await using var conn = await OpenAsync(ct);
        await using var cmd = new SqlCommand(
            "INSERT INTO dbo.Notes (Text) OUTPUT inserted.Id, inserted.Text, inserted.CreatedUtc VALUES (@t)", conn)
            { RetryLogicProvider = _retry };
        cmd.Parameters.Add(new SqlParameter("@t", System.Data.SqlDbType.NVarChar, 500) { Value = text }); // parameterised: no SQL injection
        await using var r = await cmd.ExecuteReaderAsync(ct);
        await r.ReadAsync(ct);
        return new Note(r.GetInt32(0), r.GetString(1), r.GetDateTime(2));
    }
}
