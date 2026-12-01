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
        Assert.IsType<SplitIlluminatedButtonState>(button!.State);
        Assert.Equal(IlluminatedButtonKind.Split, button.Kind);
        Assert.Equal("split", await database.Scalar("SELECT kind::text FROM illuminated_button WHERE name='split'"));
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
        Assert.Equal(3L, await database.Scalar("SELECT count(*) FROM information_schema.columns WHERE table_name='illuminated_button'"));
        var button = await new IlluminatedButtonRepository(context).GetByName("single");
        Assert.IsType<SingleIlluminatedButtonState>(button!.State);
        Assert.Equal("test", button.StationId);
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
    [InlineData("UPDATE illuminated_button SET kind='invalid' WHERE name='single'", PostgresErrorCodes.InvalidTextRepresentation)]
    [InlineData("UPDATE illuminated_button_state SET kind='split',is_lit=NULL,upper_is_lit=false,lower_is_lit=false WHERE name='single'", PostgresErrorCodes.ForeignKeyViolation)]
    [InlineData("UPDATE illuminated_button_state SET upper_is_lit=true WHERE name='single'", PostgresErrorCodes.CheckViolation)]
    [InlineData("UPDATE illuminated_button_state SET lower_is_lit=NULL WHERE name='split'", PostgresErrorCodes.CheckViolation)]
    public async Task DatabaseRejectsInvalidKindsShapesAndDefinitionStateMismatch(string sql, string sqlState)
    {
        await database.ResetButtons();
        var error = await Assert.ThrowsAsync<PostgresException>(() => database.Execute(sql));
        Assert.Equal(sqlState, error.SqlState);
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
            new() { Name = "ef-single", StationId = "test", Kind = IlluminatedButtonKind.Single,
                State = new SingleIlluminatedButtonState { Name = "ef-single", IsLit = true, OperatedAt = dateTimeRepository.GetNow().AddDays(-1) } },
            new() { Name = "ef-split", StationId = "test", Kind = IlluminatedButtonKind.Split,
                State = new SplitIlluminatedButtonState { Name = "ef-split", LowerIsLit = true, OperatedAt = dateTimeRepository.GetNow().AddDays(-1) } });
        await context.SaveChangesAsync(TestContext.Current.CancellationToken);
        var repository = new IlluminatedButtonRepository(context);
        var single = Assert.IsType<SingleIlluminatedButtonState>((await repository.GetByName("ef-single"))!.State);
        var split = Assert.IsType<SplitIlluminatedButtonState>((await repository.GetByName("ef-split"))!.State);
        Assert.True(single.IsLit);
        Assert.True(split.LowerIsLit);
        Assert.False(single.IsPressed);
        Assert.False(split.IsPressed);
        Assert.Equal(now.AddDays(-1), single.OperatedAt);
        Assert.Equal(now.AddDays(-1), split.OperatedAt);
    }
}
