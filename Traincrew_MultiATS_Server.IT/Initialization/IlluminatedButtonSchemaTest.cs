using Traincrew_MultiATS_Server.IT.Fixture;

namespace Traincrew_MultiATS_Server.IT.Initialization;

public class IlluminatedButtonSchemaTest
{
    [Fact]
    public async Task FreshMigrationCreatesEmptyTablesMatchingSchemaWithoutOperationTimeDefault()
    {
        await using var database = new IlluminatedButtonDatabase();
        await database.CreateDatabase();
        var directory = Path.Combine(AppContext.BaseDirectory, "Database", "migrations");
        var files = Directory.GetFiles(directory, "*.sql").OrderBy(Path.GetFileName);
        foreach (var file in files)
        {
            await database.Execute(await File.ReadAllTextAsync(file, TestContext.Current.CancellationToken));
        }
        await using var fresh = new IlluminatedButtonDatabase();
        await fresh.InitializeAsync();
        const string columns = """
            SELECT string_agg(table_name || ':' || column_name || ':' || udt_name || ':' || is_nullable || ':' || coalesce(column_default,''), ',' ORDER BY table_name,ordinal_position)
            FROM information_schema.columns WHERE table_name IN ('illuminated_button','illuminated_button_state','single_illuminated_button','split_illuminated_button','single_illuminated_button_lamp_state','split_illuminated_button_lamp_state')
            """;
        Assert.Equal(await fresh.Scalar(columns), await database.Scalar(columns));
        Assert.Equal(0L, await database.Scalar("SELECT count(*) FROM illuminated_button"));
        Assert.Equal(0L, await database.Scalar("SELECT count(*) FROM illuminated_button_state"));
        Assert.Equal(0L, await database.Scalar("SELECT count(*) FROM single_illuminated_button_lamp_state"));
        Assert.Equal(0L, await database.Scalar("SELECT count(*) FROM split_illuminated_button_lamp_state"));
        Assert.Equal(0L, await database.Scalar("SELECT count(*) FROM pg_type WHERE typname='illuminated_button_kind'"));
        Assert.Equal(1L, await database.Scalar("""
            SELECT count(*) FROM information_schema.columns
            WHERE table_name='illuminated_button_state' AND column_name='operated_at'
              AND data_type='timestamp without time zone' AND is_nullable='NO' AND column_default IS NULL
            """));
    }
}
