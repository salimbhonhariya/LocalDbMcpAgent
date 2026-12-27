using System.ComponentModel;
using McpServer.Data;
using Microsoft.Data.Sqlite;
using ModelContextProtocol.Server;

namespace McpServer.Tools;

/// <summary>
/// Each [McpServerTool] method becomes a tool Claude can call. The [Description]
/// text is what Claude reads to decide when and how to call it, so keep it precise.
/// Parameters are bound from the tool call's JSON arguments; StoreRepository comes from DI.
/// </summary>
[McpServerToolType]
public sealed class StoreTools
{
    [McpServerTool(Name = "list_products", ReadOnly = true)]
    [Description("Lists products in the local store database, optionally filtered by category (e.g. Peripherals, Displays, Audio, Accessories).")]
    public static IReadOnlyList<Product> ListProducts(
        StoreRepository repo,
        [Description("Optional category to filter by. Omit for all products.")] string? category = null)
        => repo.ListProducts(category);

    [McpServerTool(Name = "get_product", ReadOnly = true)]
    [Description("Gets one product by its numeric id. Returns null if it does not exist.")]
    public static Product? GetProduct(StoreRepository repo, [Description("Product id")] long id)
        => repo.GetProduct(id);

    [McpServerTool(Name = "search_products", ReadOnly = true)]
    [Description("Finds products whose name contains the given text (case-insensitive).")]
    public static IReadOnlyList<Product> SearchProducts(StoreRepository repo, [Description("Text to look for in product names")] string term)
        => repo.SearchProducts(term);

    [McpServerTool(Name = "get_customer_orders", ReadOnly = true)]
    [Description("Lists orders, with line totals, for customers whose name contains the given text.")]
    public static IReadOnlyList<OrderLine> GetCustomerOrders(StoreRepository repo, [Description("Full or partial customer name")] string customerName)
        => repo.GetOrdersForCustomer(customerName);

    [McpServerTool(Name = "update_stock", Destructive = true)]
    [Description("Sets the stock count of a product. This writes to the database.")]
    public static string UpdateStock(StoreRepository repo, [Description("Product id")] long productId, [Description("New stock count, 0 or more")] long newStock)
    {
        if (newStock < 0) return "newStock must be 0 or more.";
        return repo.UpdateStock(productId, newStock)
            ? $"Product {productId} stock set to {newStock}."
            : $"No product with id {productId}.";
    }

    [McpServerTool(Name = "query_database", ReadOnly = true)]
    [Description("""
        Runs a read-only SQL query (SQLite dialect) against the local database and returns the rows.
        Tables: Customers(Id, Name, City), Products(Id, Name, Category, Price, Stock),
        Orders(Id, CustomerId, ProductId, Quantity, OrderedOn as 'YYYY-MM-DD').
        Writes are rejected by the database.
        """)]
    public static object QueryDatabase(
        StoreRepository repo,
        [Description("A SELECT statement")] string sql,
        [Description("Maximum rows to return (default 100)")] int maxRows = 100)
    {
        try
        {
            return repo.RunReadOnlyQuery(sql, Math.Clamp(maxRows, 1, 1000));
        }
        catch (SqliteException ex)
        {
            // Returned as a result (not thrown) so Claude sees the message and can fix its SQL.
            return new { error = ex.Message };
        }
    }
}
