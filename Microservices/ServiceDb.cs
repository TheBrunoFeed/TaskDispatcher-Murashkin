using Microsoft.Data.Sqlite;

namespace Dispatcher.Microservices;

internal sealed class ServiceDb(string path)
{
    private readonly string connection = new SqliteConnectionStringBuilder { DataSource = path, DefaultTimeout = 5 }.ToString();

    public int Execute(string sql, params (string, object?)[] args)
    {
        using var db = Open();
        using var cmd = Command(db, sql, args);
        return cmd.ExecuteNonQuery();
    }

    public T Scalar<T>(string sql, params (string, object?)[] args)
    {
        using var db = Open();
        using var cmd = Command(db, sql, args);
        return (T)cmd.ExecuteScalar()!;
    }

    public List<T> Query<T>(string sql, Func<SqliteDataReader, T> map, params (string, object?)[] args)
    {
        using var db = Open();
        using var cmd = Command(db, sql, args);
        using var reader = cmd.ExecuteReader();
        var rows = new List<T>();
        while (reader.Read()) rows.Add(map(reader));
        return rows;
    }

    private SqliteConnection Open()
    {
        var db = new SqliteConnection(connection);
        db.Open();
        return db;
    }

    private static SqliteCommand Command(SqliteConnection db, string sql, (string Name, object? Value)[] args)
    {
        var cmd = db.CreateCommand();
        cmd.CommandText = sql;
        foreach (var arg in args) cmd.Parameters.AddWithValue(arg.Name, arg.Value ?? DBNull.Value);
        return cmd;
    }
}
