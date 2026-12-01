using Traincrew_MultiATS_Server.Common.Models;
using Traincrew_MultiATS_Server.IT.Fixture;

namespace Traincrew_MultiATS_Server.IT.Initialization;

public class IlluminatedButtonMigrationTest
{
    [Fact]
    public async Task ForwardMigrationPreservesExistingStatesAndMatchesFreshSchema()
    {
        await using var database = new IlluminatedButtonDatabase();
        await database.CreateDatabase();
        var directory = Path.Combine(AppContext.BaseDirectory, "Database", "migrations");
        var files = Directory.GetFiles(directory, "*.sql").OrderBy(Path.GetFileName).ToList();
        foreach (var file in files.Where(file => string.CompareOrdinal(Path.GetFileName(file), "20261201070000") < 0))
        {
            await database.Execute(await File.ReadAllTextAsync(file, TestContext.Current.CancellationToken));
        }
        await database.Execute("""
            INSERT INTO station (id,name,is_station,is_passenger_station) VALUES ('test','migration IT',false,false);
            INSERT INTO illuminated_button (name,station_id,kind,is_pressed,is_lit,upper_is_lit,lower_is_lit)
                VALUES ('single','test',0,true,true,NULL,NULL), ('split','test',1,true,NULL,true,false);
            """);
        await database.Execute(await File.ReadAllTextAsync(Path.Combine(directory, "20261201070000_split_illuminated_button_state.sql"), TestContext.Current.CancellationToken));
        await database.Execute(await File.ReadAllTextAsync(Path.Combine(directory, "20261201080000_add_illuminated_button_operated_at.sql"), TestContext.Current.CancellationToken));
        database.ConfigureDataSource();
        await using var context = database.CreateContext();
        var service = database.CreateService(context);
        var single = await service.GetState("single");
        var split = await service.GetState("split");
        Assert.True(single.IsPressed);
        Assert.True(single.IsLit);
        Assert.True(split.IsPressed);
        Assert.True(split.UpperIsLit);
        Assert.False(split.LowerIsLit);
        Assert.Equal(IlluminatedButtonKind.Split, split.Kind);
        // 移行前から残る押下は、時刻が不明でも次の復帰周期で戻る。
        await service.ResetPressedButtonsAsync();
        Assert.False((await service.GetState("single")).IsPressed);
        Assert.False((await service.GetState("split")).IsPressed);
        Assert.True((await service.GetState("split")).UpperIsLit);
        await service.SetPressed(new() { Name = "single", IsPressed = false });
        Assert.True((await service.GetState("single")).IsLit);

        await using var fresh = new IlluminatedButtonDatabase();
        await fresh.InitializeAsync();
        Assert.Equal(0L, await fresh.Scalar("SELECT count(*) FROM illuminated_button"));
        Assert.Equal(0L, await fresh.Scalar("SELECT count(*) FROM illuminated_button_state"));
        const string columns = """
            SELECT string_agg(table_name || ':' || column_name || ':' || udt_name || ':' || is_nullable, ',' ORDER BY table_name,ordinal_position)
            FROM information_schema.columns WHERE table_name IN ('illuminated_button','illuminated_button_state')
            """;
        Assert.Equal(await fresh.Scalar(columns), await database.Scalar(columns));
    }
}
