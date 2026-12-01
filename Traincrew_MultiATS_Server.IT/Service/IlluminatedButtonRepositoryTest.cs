using Microsoft.EntityFrameworkCore;
using Moq;
using Npgsql;
using Traincrew_MultiATS_Server.Common.Models;
using Traincrew_MultiATS_Server.IT.Fixture;
using Traincrew_MultiATS_Server.Models;
using Traincrew_MultiATS_Server.Repositories.Datetime;
using Traincrew_MultiATS_Server.Repositories.IlluminatedButton;

namespace Traincrew_MultiATS_Server.IT.Service;

[Collection("IlluminatedButtons")]
public class IlluminatedButtonRepositoryTest(IlluminatedButtonDatabase database)
{
    [Theory]
    [InlineData(false, false)]
    [InlineData(false, true)]
    [InlineData(true, false)]
    [InlineData(true, true)]
    public async Task RealPostgresPreservesEverySplitCombinationThroughPressAndRelease(bool upper, bool lower)
    {
        await database.ResetButtons();
        await using var context = database.CreateContext();
        var service = database.CreateService(context);
        await service.SetLamp("split", IlluminatedButtonLamp.Upper, upper);
        await service.SetLamp("split", IlluminatedButtonLamp.Lower, lower);
        foreach (var pressed in new[] { true, false })
        {
            var result = await service.SetPressed(new() { Name = "split", IsPressed = pressed });
            Assert.Equal(pressed, result.IsPressed);
            Assert.Equal(upper, result.UpperIsLit);
            Assert.Equal(lower, result.LowerIsLit);
            Assert.Null(result.IsLit);
        }
        var button = await new IlluminatedButtonRepository(context).GetByName("split");
        Assert.IsType<SplitIlluminatedButton>(button);
        Assert.Equal(1L, await database.Scalar("SELECT count(*) FROM split_illuminated_button WHERE name='split'"));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task SingleLampIsIndependentAndDefinitionIsUnchanged(bool lit)
    {
        await database.ResetButtons();
        await using var context = database.CreateContext();
        var service = database.CreateService(context);
        await service.SetLamp("single", IlluminatedButtonLamp.Single, lit);
        foreach (var pressed in new[] { true, false })
        {
            var result = await service.SetPressed(new() { Name = "single", IsPressed = pressed });
            Assert.Equal(pressed, result.IsPressed);
            Assert.Equal(lit, result.IsLit);
            Assert.Null(result.UpperIsLit);
            Assert.Null(result.LowerIsLit);
        }
        Assert.Equal(2L, await database.Scalar("SELECT count(*) FROM information_schema.columns WHERE table_name='illuminated_button'"));
        var button = await new IlluminatedButtonRepository(context).GetByName("single");
        Assert.IsType<SingleIlluminatedButton>(button);
        Assert.Equal("test", button!.StationId);
    }

    [Fact]
    public async Task SeparateContextsOnlyUpdateTheirOwnStateColumns()
    {
        await database.ResetButtons();
        await using var first = database.CreateContext();
        await using var second = database.CreateContext();
        await second.IlluminatedButtonStates.AsTracking().SingleAsync(state => state.Name == "split", TestContext.Current.CancellationToken);
        var firstService = database.CreateService(first);
        var secondService = database.CreateService(second);
        await firstService.SetPressed(new() { Name = "split", IsPressed = true });
        await secondService.SetLamp("split", IlluminatedButtonLamp.Upper, true);
        var result = await firstService.SetLamp("split", IlluminatedButtonLamp.Lower, true);
        Assert.True(result.IsPressed);
        Assert.True(result.UpperIsLit);
        Assert.True(result.LowerIsLit);
        Assert.False((await secondService.GetState("single")).IsLit);
        Assert.Equal(2, (await secondService.GetAllButtonData()).Count);
    }

    [Theory]
    [InlineData("INSERT INTO single_illuminated_button (name) VALUES ('missing')", PostgresErrorCodes.ForeignKeyViolation)]
    [InlineData("INSERT INTO split_illuminated_button_lamp_state (name,upper_is_lit,lower_is_lit) VALUES ('single',false,false)", PostgresErrorCodes.ForeignKeyViolation)]
    [InlineData("INSERT INTO single_illuminated_button_lamp_state (name,is_lit) VALUES ('split',false)", PostgresErrorCodes.ForeignKeyViolation)]
    [InlineData("UPDATE single_illuminated_button_lamp_state SET is_lit=NULL WHERE name='single'", PostgresErrorCodes.NotNullViolation)]
    [InlineData("UPDATE split_illuminated_button_lamp_state SET lower_is_lit=NULL WHERE name='split'", PostgresErrorCodes.NotNullViolation)]
    [InlineData("INSERT INTO illuminated_button (name,station_id) VALUES ('single','test')", PostgresErrorCodes.UniqueViolation)]
    public async Task DatabaseRejectsMissingParentsWrongLampTypesNullLampsAndDuplicateNames(string sql, string sqlState)
    {
        await database.ResetButtons();
        var error = await Assert.ThrowsAsync<PostgresException>(() => database.Execute(sql));
        Assert.Equal(sqlState, error.SqlState);
    }

    [Theory]
    [InlineData("DELETE FROM single_illuminated_button_lamp_state WHERE name='single'")]
    [InlineData("DELETE FROM illuminated_button_state WHERE name='single'")]
    [InlineData("DELETE FROM single_illuminated_button_lamp_state WHERE name='single'; DELETE FROM single_illuminated_button WHERE name='single'")]
    [InlineData("INSERT INTO split_illuminated_button VALUES ('single'); INSERT INTO split_illuminated_button_lamp_state VALUES ('single',true,false)")]
    public async Task IncompleteOrAmbiguousMasterIsRejectedBeforePressOrLampUpdate(string sql)
    {
        await database.ResetButtons();
        await database.Execute(sql);
        await using var context = database.CreateContext();
        var service = database.CreateService(context);
        await Assert.ThrowsAsync<InvalidOperationException>(() => service.GetState("single"));
        await Assert.ThrowsAsync<InvalidOperationException>(() => service.GetAllButtonData());
        await Assert.ThrowsAsync<InvalidOperationException>(() => service.SetPressed(new() { Name = "single", IsPressed = true }));
        await Assert.ThrowsAsync<InvalidOperationException>(() => service.SetLamp("single", IlluminatedButtonLamp.Single, true));
        Assert.Equal(0L, await database.Scalar("SELECT count(*) FROM illuminated_button_state WHERE is_pressed"));
        Assert.Equal(0L, await database.Scalar("SELECT count(*) FROM single_illuminated_button_lamp_state WHERE is_lit"));
    }

    [Fact]
    public async Task ResetStillReleasesCommonPressWhenMasterIsAmbiguousWithoutChangingLamps()
    {
        await database.ResetButtons();
        await database.Execute("""
            INSERT INTO split_illuminated_button VALUES ('single');
            INSERT INTO split_illuminated_button_lamp_state VALUES ('single',true,false);
            UPDATE single_illuminated_button_lamp_state SET is_lit=true WHERE name='single';
            UPDATE illuminated_button_state SET is_pressed=true,operated_at='2026-12-01 12:00:00' WHERE name='single';
            """);
        await using var context = database.CreateContext();
        await new IlluminatedButtonRepository(context).ResetPressedButtonsAsync(new(2026, 12, 1, 12, 0, 2));
        Assert.Equal(false, await database.Scalar("SELECT is_pressed FROM illuminated_button_state WHERE name='single'"));
        Assert.Equal(true, await database.Scalar("SELECT is_lit FROM single_illuminated_button_lamp_state WHERE name='single'"));
        Assert.Equal(true, await database.Scalar("SELECT upper_is_lit FROM split_illuminated_button_lamp_state WHERE name='single'"));
        Assert.Equal(false, await database.Scalar("SELECT lower_is_lit FROM split_illuminated_button_lamp_state WHERE name='single'"));
    }

    [Fact]
    public async Task ResetUsesStrictOneSecondBoundaryAndLatestPressTime()
    {
        await database.ResetButtons();
        await using var first = database.CreateContext();
        await using var second = database.CreateContext();
        var operation = new IlluminatedButtonRepository(first);
        var reset = new IlluminatedButtonRepository(second);
        var now = new DateTime(2026, 12, 1, 12, 0, 0);
        await operation.SetPressed("split", true, now);
        await reset.ResetPressedButtonsAsync(now.AddSeconds(1));
        Assert.True((await operation.GetByName("split"))!.State.IsPressed);
        await operation.SetPressed("split", true, now.AddMilliseconds(800));
        await reset.ResetPressedButtonsAsync(now.AddMilliseconds(1001));
        Assert.True((await operation.GetByName("split"))!.State.IsPressed);
        await reset.ResetPressedButtonsAsync(now.AddMilliseconds(1801));
        var result = (await operation.GetByName("split"))!.State;
        Assert.False(result.IsPressed);
        Assert.Equal(now.AddMilliseconds(1801), result.OperatedAt);
        await operation.SetPressed("single", false, now);
        await reset.ResetPressedButtonsAsync(now.AddSeconds(3));
        Assert.Equal(now, (await operation.GetByName("single"))!.State.OperatedAt);
    }

    [Fact]
    public async Task EfRegistrationPersistsBothStateTypesWithPreviousDayOperationTime()
    {
        await database.ResetButtons();
        await using var context = database.CreateContext();
        var now = new DateTime(2026, 12, 1, 12, 0, 0);
        var dateTimeRepository = Mock.Of<IDateTimeRepository>(clock => clock.GetNow() == now);
        context.IlluminatedButtons.AddRange(
            new SingleIlluminatedButton { Name = "ef-single", StationId = "test",
                State = new() { Name = "ef-single", OperatedAt = dateTimeRepository.GetNow().AddDays(-1) },
                LampState = new() { Name = "ef-single", IsLit = true } },
            new SplitIlluminatedButton { Name = "ef-split", StationId = "test",
                State = new() { Name = "ef-split", OperatedAt = dateTimeRepository.GetNow().AddDays(-1) },
                LampState = new() { Name = "ef-split", LowerIsLit = true } });
        await context.SaveChangesAsync(TestContext.Current.CancellationToken);
        var repository = new IlluminatedButtonRepository(context);
        var single = Assert.IsType<SingleIlluminatedButton>(await repository.GetByName("ef-single"));
        var split = Assert.IsType<SplitIlluminatedButton>(await repository.GetByName("ef-split"));
        Assert.True(single.LampState.IsLit);
        Assert.True(split.LampState.LowerIsLit);
        Assert.False(single.State.IsPressed);
        Assert.False(split.State.IsPressed);
        Assert.Equal(now.AddDays(-1), single.State.OperatedAt);
        Assert.Equal(now.AddDays(-1), split.State.OperatedAt);
    }
}
