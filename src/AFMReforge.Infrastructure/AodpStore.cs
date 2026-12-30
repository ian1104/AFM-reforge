using System.Globalization;
using AFMReforge.Core;
using Microsoft.Data.Sqlite;

namespace AFMReforge.Infrastructure;

/// <summary>
/// Shared prices are kept in their own database file, so captured data and its schema stay untouched.
/// Only the newest price of each item, place and quality is kept, and 14 days of history.
/// </summary>
public sealed class AodpStore
{
    private readonly string _connectionString;

    public AodpStore(string databasePath)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(databasePath);
        _connectionString = new SqliteConnectionStringBuilder { DataSource = databasePath, Mode = SqliteOpenMode.ReadWriteCreate }.ToString();

        using var connection = Open();
        using var command = connection.CreateCommand();
        command.CommandText = """
            CREATE TABLE IF NOT EXISTS prices (
                Server TEXT NOT NULL, ItemId TEXT NOT NULL, LocationId TEXT NOT NULL, Quality INTEGER NOT NULL,
                SellMin TEXT NOT NULL, SellDate TEXT, BuyMax TEXT NOT NULL, BuyDate TEXT,
                PRIMARY KEY (Server, ItemId, LocationId, Quality));
            CREATE TABLE IF NOT EXISTS days (
                Server TEXT NOT NULL, ItemId TEXT NOT NULL, LocationId TEXT NOT NULL, Quality INTEGER NOT NULL,
                Day TEXT NOT NULL, AveragePrice TEXT NOT NULL, Count INTEGER NOT NULL,
                PRIMARY KEY (Server, ItemId, LocationId, Quality, Day));
            """;
        command.ExecuteNonQuery();
    }

    public void SavePrices(string server, IReadOnlyCollection<AodpPrice> prices)
    {
        Save("""
            INSERT OR REPLACE INTO prices (Server, ItemId, LocationId, Quality, SellMin, SellDate, BuyMax, BuyDate)
            VALUES ($0, $1, $2, $3, $4, $5, $6, $7);
            """,
            prices.Where(x => x.SellPriceMin > 0 || x.BuyPriceMax > 0)
                .Select(x => new object?[] { server, x.ItemId, x.LocationId, x.Quality, Text(x.SellPriceMin), Text(x.SellDate), Text(x.BuyPriceMax), Text(x.BuyDate) }));
        Save("DELETE FROM prices WHERE Server = $0 AND ItemId = $1 AND LocationId = $2 AND Quality = $3;",
            prices.Where(x => x.SellPriceMin <= 0 && x.BuyPriceMax <= 0)
                .Select(x => new object?[] { server, x.ItemId, x.LocationId, x.Quality }));
    }

    public void SaveDays(string server, IReadOnlyCollection<AodpDay> days, DateTimeOffset now)
    {
        Save("""
            INSERT OR REPLACE INTO days (Server, ItemId, LocationId, Quality, Day, AveragePrice, Count)
            VALUES ($0, $1, $2, $3, $4, $5, $6);
            """,
            days.Where(x => now - x.Day <= TimeSpan.FromDays(14))
                .Select(x => new object?[] { server, x.ItemId, x.LocationId, x.Quality, Text(x.Day), Text(x.AveragePrice), x.Count }));
        Save("DELETE FROM days WHERE Day < $0;", [[Text(now.AddDays(-14))]]);
    }

    public SharedMarket Read(string server)
    {
        using var connection = Open();
        var prices = new List<AodpPrice>();
        var days = new List<AodpDay>();

        using (var command = connection.CreateCommand())
        {
            command.CommandText = "SELECT ItemId, LocationId, Quality, SellMin, SellDate, BuyMax, BuyDate FROM prices WHERE Server = $server;";
            command.Parameters.AddWithValue("$server", server);
            using var reader = command.ExecuteReader();
            while (reader.Read())
                prices.Add(new AodpPrice(reader.GetString(0), reader.GetString(1), reader.GetByte(2),
                    Money(reader.GetString(3)), reader.IsDBNull(4) ? null : Time(reader.GetString(4)),
                    Money(reader.GetString(5)), reader.IsDBNull(6) ? null : Time(reader.GetString(6))));
        }

        using (var command = connection.CreateCommand())
        {
            command.CommandText = "SELECT ItemId, LocationId, Quality, Day, AveragePrice, Count FROM days WHERE Server = $server;";
            command.Parameters.AddWithValue("$server", server);
            using var reader = command.ExecuteReader();
            while (reader.Read())
                days.Add(new AodpDay(reader.GetString(0), reader.GetString(1), reader.GetByte(2),
                    Time(reader.GetString(3)), Money(reader.GetString(4)), reader.GetInt64(5)));
        }

        return new SharedMarket(prices, days);
    }

    private void Save(string sql, IEnumerable<object?[]> rows)
    {
        using var connection = Open();
        using var transaction = connection.BeginTransaction();
        using var command = connection.CreateCommand();
        command.Transaction = transaction;
        command.CommandText = sql;

        foreach (var row in rows)
        {
            command.Parameters.Clear();
            for (var i = 0; i < row.Length; i++)
                command.Parameters.AddWithValue("$" + i.ToString(CultureInfo.InvariantCulture), row[i] ?? DBNull.Value);
            command.ExecuteNonQuery();
        }

        transaction.Commit();
    }

    private SqliteConnection Open()
    {
        var connection = new SqliteConnection(_connectionString);
        connection.Open();
        return connection;
    }

    private static string Text(decimal value) => value.ToString(CultureInfo.InvariantCulture);
    private static string? Text(DateTimeOffset? value) => value?.ToUniversalTime().ToString("O", CultureInfo.InvariantCulture);
    private static decimal Money(string value) => decimal.Parse(value, CultureInfo.InvariantCulture);
    private static DateTimeOffset Time(string value) => DateTimeOffset.Parse(value, CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind);
}
