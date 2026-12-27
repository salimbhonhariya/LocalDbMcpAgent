using Microsoft.Data.Sqlite;

namespace McpServer.Data;

/// <summary>Owns the local SQLite file: connection strings, schema and sample data.</summary>
public sealed class Database(string path)
{
    public string Path { get; } = path;

    public SqliteConnection OpenReadWrite() => Open(SqliteOpenMode.ReadWriteCreate);

    /// <summary>Read-only connection: SQLite itself rejects INSERT/UPDATE/DELETE/DDL on it.</summary>
    public SqliteConnection OpenReadOnly() => Open(SqliteOpenMode.ReadOnly);

    private SqliteConnection Open(SqliteOpenMode mode)
    {
        var cs = new SqliteConnectionStringBuilder { DataSource = Path, Mode = mode }.ToString();
        var conn = new SqliteConnection(cs);
        conn.Open();
        return conn;
    }

    public void EnsureCreatedAndSeeded()
    {
        using var conn = OpenReadWrite();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = """
            CREATE TABLE IF NOT EXISTS Customers (
                Id    INTEGER PRIMARY KEY,
                Name  TEXT NOT NULL,
                City  TEXT NOT NULL
            );
            CREATE TABLE IF NOT EXISTS Products (
                Id       INTEGER PRIMARY KEY,
                Name     TEXT NOT NULL,
                Category TEXT NOT NULL,
                Price    REAL NOT NULL,
                Stock    INTEGER NOT NULL
            );
            CREATE TABLE IF NOT EXISTS Orders (
                Id         INTEGER PRIMARY KEY,
                CustomerId INTEGER NOT NULL REFERENCES Customers(Id),
                ProductId  INTEGER NOT NULL REFERENCES Products(Id),
                Quantity   INTEGER NOT NULL,
                OrderedOn  TEXT NOT NULL
            );
            """;
        cmd.ExecuteNonQuery();

        cmd.CommandText = "SELECT COUNT(*) FROM Products";
        if ((long)cmd.ExecuteScalar()! > 0) return;

        cmd.CommandText = """
            INSERT INTO Customers (Id, Name, City) VALUES
                (1, 'Contoso Ltd',    'Seattle'),
                (2, 'Fabrikam Inc',   'Chicago'),
                (3, 'Northwind Shop', 'Austin');
            INSERT INTO Products (Id, Name, Category, Price, Stock) VALUES
                (1, 'Mechanical Keyboard', 'Peripherals', 129.99, 42),
                (2, 'Wireless Mouse',      'Peripherals',  39.50, 120),
                (3, '27in 4K Monitor',     'Displays',    349.00, 15),
                (4, 'USB-C Dock',          'Accessories', 189.00, 0),
                (5, 'Noise-Cancel Headset','Audio',       219.00, 33);
            INSERT INTO Orders (Id, CustomerId, ProductId, Quantity, OrderedOn) VALUES
                (1, 1, 1, 5,  '2026-11-02'),
                (2, 1, 3, 2,  '2026-11-15'),
                (3, 2, 2, 25, '2026-12-01'),
                (4, 3, 5, 3,  '2026-12-10'),
                (5, 2, 4, 4,  '2026-12-20');
            """;
        cmd.ExecuteNonQuery();
    }
}
