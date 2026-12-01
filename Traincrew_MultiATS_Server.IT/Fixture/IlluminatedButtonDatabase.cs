using Microsoft.EntityFrameworkCore;
using Npgsql;
using Traincrew_MultiATS_Server.Data;
using Traincrew_MultiATS_Server.Models;
using Traincrew_MultiATS_Server.Repositories.Datetime;
using Traincrew_MultiATS_Server.Repositories.IlluminatedButton;
using Traincrew_MultiATS_Server.Services;

namespace Traincrew_MultiATS_Server.IT.Fixture;

[CollectionDefinition("IlluminatedButtons")]
public class IlluminatedButtonCollection : ICollectionFixture<IlluminatedButtonDatabase>;

/// <summary>ローカルPostgreSQL上の専用一時DB。運用DBや既存テーブルを変更しない。</summary>
public sealed class IlluminatedButtonDatabase : IAsyncLifetime
{
    private readonly string _databaseName = "illuminated_button_it_" + Guid.NewGuid().ToString("N");
    private readonly NpgsqlConnectionStringBuilder _admin = new(
        Environment.GetEnvironmentVariable("ILLUMINATED_BUTTON_TEST_CONNECTION") ??
        "Host=127.0.0.1;Port=5432;Username=postgres;Password=postgres;Database=postgres;Pooling=false");
    private NpgsqlDataSource? _dataSource;
    private bool _created;

    public string ConnectionString => new NpgsqlConnectionStringBuilder(_admin.ConnectionString)
        { Database = _databaseName, Pooling = false }.ConnectionString;

    public async ValueTask InitializeAsync()
    {
        await CreateDatabase();
        await Execute(await File.ReadAllTextAsync(Path.Combine(AppContext.BaseDirectory, "Database", "schema.sql")));
        ConfigureDataSource();
    }

    public async Task CreateDatabase()
    {
        if (_admin.Host is not ("127.0.0.1" or "localhost" or "::1"))
        {
            throw new InvalidOperationException("Illuminated button IT requires a local disposable PostgreSQL server.");
        }
        _admin.Pooling = false;
        await using var connection = new NpgsqlConnection(_admin.ConnectionString);
        await connection.OpenAsync(TestContext.Current.CancellationToken);
        await using var command = new NpgsqlCommand($"CREATE DATABASE {_databaseName}", connection);
        await command.ExecuteNonQueryAsync(TestContext.Current.CancellationToken);
        _created = true;
    }

    public void ConfigureDataSource()
    {
        var builder = new NpgsqlDataSourceBuilder(ConnectionString);
        EnumTypeMapper.MapEnumForNpgsql(builder);
        _dataSource = builder.Build();
    }

    public ApplicationDbContext CreateContext() => new(new DbContextOptionsBuilder<ApplicationDbContext>()
        .UseNpgsql(_dataSource ?? throw new InvalidOperationException("Database has not been initialized")).Options);

    public IlluminatedButtonService CreateService(ApplicationDbContext context) => new(new IlluminatedButtonRepository(context), new DateTimeRepository());

    public async Task Execute(string sql)
    {
        await using var connection = new NpgsqlConnection(ConnectionString);
        await connection.OpenAsync(TestContext.Current.CancellationToken);
        await using var command = new NpgsqlCommand(sql, connection);
        await command.ExecuteNonQueryAsync(TestContext.Current.CancellationToken);
    }

    public async Task<object?> Scalar(string sql)
    {
        await using var connection = new NpgsqlConnection(ConnectionString);
        await connection.OpenAsync(TestContext.Current.CancellationToken);
        await using var command = new NpgsqlCommand(sql, connection);
        return await command.ExecuteScalarAsync(TestContext.Current.CancellationToken);
    }

    public async Task ResetButtons()
    {
        await Execute("""
            DELETE FROM single_illuminated_button_lamp_state;
            DELETE FROM split_illuminated_button_lamp_state;
            DELETE FROM illuminated_button_state;
            DELETE FROM single_illuminated_button;
            DELETE FROM split_illuminated_button;
            DELETE FROM illuminated_button;
            INSERT INTO station (id,name,is_station,is_passenger_station) VALUES ('test','button IT',false,false)
                ON CONFLICT (id) DO NOTHING;
            """);
        // 実マスターは登録しない。着点ボタンの登録処理と同じ初期時刻を明示する。
        var dateTimeRepository = new DateTimeRepository();
        await using var context = CreateContext();
        context.IlluminatedButtons.AddRange(
            new SingleIlluminatedButton { Name = "single", StationId = "test",
                State = new() { Name = "single", OperatedAt = dateTimeRepository.GetNow().AddDays(-1) },
                LampState = new() { Name = "single" } },
            new SplitIlluminatedButton { Name = "split", StationId = "test",
                State = new() { Name = "split", OperatedAt = dateTimeRepository.GetNow().AddDays(-1) },
                LampState = new() { Name = "split" } });
        await context.SaveChangesAsync(TestContext.Current.CancellationToken);
    }

    public async ValueTask DisposeAsync()
    {
        if (_dataSource != null)
        {
            await _dataSource.DisposeAsync();
        }
        if (!_created)
        {
            return;
        }
        await using var connection = new NpgsqlConnection(_admin.ConnectionString);
        await connection.OpenAsync();
        // 名前はこのインスタンスが生成した固定prefix + GUIDだけ。
        await using var command = new NpgsqlCommand($"DROP DATABASE {_databaseName} WITH (FORCE)", connection);
        await command.ExecuteNonQueryAsync();
    }
}
