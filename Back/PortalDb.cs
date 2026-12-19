using Npgsql;

internal static class PortalDb
{
    public static NpgsqlDataSource Connect(IConfiguration config, bool provision = false)
    {
        var demo = config.GetValue<bool>("PortalDemo");
        var connection = demo ? null : config.GetConnectionString(provision ? "Provision" : "Portal");
        if (connection is null)
        {
            var path = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                demo ? "AI-Coding-Demo" : "AI-Coding", provision ? "pgpass.conf" : "runtime.conf");
            if (!File.Exists(path))
                throw new InvalidOperationException("Run Setup-Database.cmd or configure ConnectionStrings__Portal.");
            var fields = File.ReadAllText(path).Trim().Split(':', 5);
            if (demo && (fields[0] != "127.0.0.1" || fields[1] != "55433"))
                throw new InvalidOperationException("Demo database configuration mismatch.");
            connection = new NpgsqlConnectionStringBuilder
            {
                Host = fields[0], Port = int.Parse(fields[1]), Database = provision ? File.ReadAllText(Path.Combine(Path.GetDirectoryName(path)!, "runtime.conf")).Split(':')[2] : fields[2],
                Username = fields[3], Password = fields[4], Timeout = 5, CommandTimeout = 15
            }.ConnectionString;
        }
        return NpgsqlDataSource.Create(connection);
    }

    // Only internal SQL constants are accepted. Values are bound separately.
    public static async Task<IResult> Rows(NpgsqlDataSource db, string sql, CancellationToken ct,
        params object[] values)
    {
        await using var cmd = db.CreateCommand(sql);
        foreach (var value in values) cmd.Parameters.Add(new NpgsqlParameter { Value = value });
        await using var reader = await cmd.ExecuteReaderAsync(ct);
        var rows = new List<Dictionary<string, object?>>();
        while (await reader.ReadAsync(ct))
        {
            var row = new Dictionary<string, object?>();
            for (var i = 0; i < reader.FieldCount; i++)
                row[reader.GetName(i)] = reader.IsDBNull(i) ? null :
                    reader.GetDataTypeName(i)=="jsonb" ? reader.GetFieldValue<System.Text.Json.JsonElement>(i) :
                    reader.GetValue(i);
            rows.Add(row);
        }
        return Results.Ok(rows);
    }
}
