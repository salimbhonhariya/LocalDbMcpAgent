using Microsoft.Data.Sqlite;

namespace McpServer.Data;

public sealed record Product(long Id, string Name, string Category, double Price, long Stock);
public sealed record OrderLine(long OrderId, string Customer, string Product, long Quantity, double Total, string OrderedOn);

/// <summary>The database methods the MCP tools expose. All queries are parameterized.</summary>
public sealed class StoreRepository(Database db)
{
    public IReadOnlyList<Product> ListProducts(string? category)
    {
        using var conn = db.OpenReadOnly();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = """
            SELECT Id, Name, Category, Price, Stock FROM Products
            WHERE $category IS NULL OR Category = $category COLLATE NOCASE
            ORDER BY Id
            """;
        cmd.Parameters.AddWithValue("$category", (object?)category ?? DBNull.Value);
        return ReadProducts(cmd);
    }

    public Product? GetProduct(long id)
    {
        using var conn = db.OpenReadOnly();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = "SELECT Id, Name, Category, Price, Stock FROM Products WHERE Id = $id";
        cmd.Parameters.AddWithValue("$id", id);
        return ReadProducts(cmd).FirstOrDefault();
    }

    public IReadOnlyList<Product> SearchProducts(string term)
    {
        using var conn = db.OpenReadOnly();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = "SELECT Id, Name, Category, Price, Stock FROM Products WHERE Name LIKE $term ORDER BY Name";
        cmd.Parameters.AddWithValue("$term", $"%{term}%");
        return ReadProducts(cmd);
    }

    public IReadOnlyList<OrderLine> GetOrdersForCustomer(string customerName)
    {
        using var conn = db.OpenReadOnly();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = """
            SELECT o.Id, c.Name, p.Name, o.Quantity, o.Quantity * p.Price, o.OrderedOn
            FROM Orders o
            JOIN Customers c ON c.Id = o.CustomerId
            JOIN Products  p ON p.Id = o.ProductId
            WHERE c.Name LIKE $name
            ORDER BY o.OrderedOn
            """;
        cmd.Parameters.AddWithValue("$name", $"%{customerName}%");
        using var r = cmd.ExecuteReader();
        var list = new List<OrderLine>();
        while (r.Read())
            list.Add(new OrderLine(r.GetInt64(0), r.GetString(1), r.GetString(2), r.GetInt64(3), r.GetDouble(4), r.GetString(5)));
        return list;
    }

    public bool UpdateStock(long productId, long newStock)
    {
        using var conn = db.OpenReadWrite();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = "UPDATE Products SET Stock = $stock WHERE Id = $id";
        cmd.Parameters.AddWithValue("$stock", newStock);
        cmd.Parameters.AddWithValue("$id", productId);
        return cmd.ExecuteNonQuery() == 1;
    }

    /// <summary>Runs arbitrary SQL on a read-only connection, so only reads can succeed.</summary>
    public List<Dictionary<string, object?>> RunReadOnlyQuery(string sql, int maxRows)
    {
        using var conn = db.OpenReadOnly();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = sql;
        using var r = cmd.ExecuteReader();
        var rows = new List<Dictionary<string, object?>>();
        while (rows.Count < maxRows && r.Read())
        {
            var row = new Dictionary<string, object?>(r.FieldCount);
            for (var i = 0; i < r.FieldCount; i++)
                row[r.GetName(i)] = r.IsDBNull(i) ? null : r.GetValue(i);
            rows.Add(row);
        }
        return rows;
    }

    private static List<Product> ReadProducts(SqliteCommand cmd)
    {
        using var r = cmd.ExecuteReader();
        var list = new List<Product>();
        while (r.Read())
            list.Add(new Product(r.GetInt64(0), r.GetString(1), r.GetString(2), r.GetDouble(3), r.GetInt64(4)));
        return list;
    }
}
