using Microsoft.Extensions.DependencyInjection;
using Traincrew_MultiATS_Server.IT.Fixture;
using Traincrew_MultiATS_Server.Models;
using Traincrew_MultiATS_Server.Repositories.IlluminatedButton;

namespace Traincrew_MultiATS_Server.IT.Service;

[Collection("WebApplication")]
public class IlluminatedButtonRepositoryTest(WebApplicationFixture factory) : IAsyncLifetime
{
    private readonly IlluminatedButtonTestData _data = new(factory, "IT_IlluminatedButton_Repository");

    public ValueTask InitializeAsync() => _data.InitializeAsync();
    public ValueTask DisposeAsync() => _data.DisposeAsync();

    [Fact]
    public async Task RegistrationPreservesTypesLampsAndPreviousDayOperationTime()
    {
        var before = DateTime.Now.AddDays(-1).AddTicks(-10);
        await _data.CreateButtons(true, false, true);
        var after = DateTime.Now.AddDays(-1);
        await using var scope = factory.Services.CreateAsyncScope();
        var repository = scope.ServiceProvider.GetRequiredService<IIlluminatedButtonRepository>();
        var single = Assert.IsType<SingleIlluminatedButton>(await repository.GetByName(_data.SingleName));
        var split = Assert.IsType<SplitIlluminatedButton>(await repository.GetByName(_data.SplitName));
        Assert.True(single.LampState.IsLit);
        Assert.False(split.LampState.UpperIsLit);
        Assert.True(split.LampState.LowerIsLit);
        Assert.False(single.State.IsPressed);
        Assert.False(split.State.IsPressed);
        Assert.InRange(single.State.OperatedAt, before, after);
        Assert.InRange(split.State.OperatedAt, before, after);
    }

    [Fact]
    public async Task ResetUsesStrictOneSecondBoundaryAndLatestPressTimeWithoutChangingLamps()
    {
        await _data.CreateButtons(true, true, true);
        await using var operationScope = factory.Services.CreateAsyncScope();
        await using var resetScope = factory.Services.CreateAsyncScope();
        var operation = operationScope.ServiceProvider.GetRequiredService<IIlluminatedButtonRepository>();
        var reset = resetScope.ServiceProvider.GetRequiredService<IIlluminatedButtonRepository>();
        // 共有ホストの実時計による復帰と競合しない未来時刻を使い、時素を待たずに判定する。
        var now = DateTime.Today.AddDays(2);
        await operation.SetPressed(_data.SplitName, true, now);
        await reset.ResetPressedButtonsAsync(now.AddSeconds(1));
        Assert.True((await operation.GetByName(_data.SplitName))!.State.IsPressed);
        await operation.SetPressed(_data.SplitName, true, now.AddMilliseconds(800));
        await reset.ResetPressedButtonsAsync(now.AddMilliseconds(1001));
        Assert.True((await operation.GetByName(_data.SplitName))!.State.IsPressed);
        await reset.ResetPressedButtonsAsync(now.AddMilliseconds(1801));
        var split = Assert.IsType<SplitIlluminatedButton>(await operation.GetByName(_data.SplitName));
        Assert.False(split.State.IsPressed);
        Assert.Equal(now.AddMilliseconds(1801), split.State.OperatedAt);
        Assert.True(split.LampState.UpperIsLit);
        Assert.True(split.LampState.LowerIsLit);
        await operation.SetPressed(_data.SingleName, false, now);
        await reset.ResetPressedButtonsAsync(now.AddSeconds(3));
        var single = Assert.IsType<SingleIlluminatedButton>(await operation.GetByName(_data.SingleName));
        Assert.Equal(now, single.State.OperatedAt);
        Assert.True(single.LampState.IsLit);
    }

    [Fact]
    public async Task SeparateScopesOnlyUpdateTheirOwnStateColumns()
    {
        await _data.CreateButtons(false, false, false);
        await using var firstScope = factory.Services.CreateAsyncScope();
        await using var secondScope = factory.Services.CreateAsyncScope();
        var first = firstScope.ServiceProvider.GetRequiredService<IIlluminatedButtonRepository>();
        var second = secondScope.ServiceProvider.GetRequiredService<IIlluminatedButtonRepository>();
        var old = Assert.IsType<SplitIlluminatedButton>(await second.GetByName(_data.SplitName));
        await first.SetPressed(_data.SplitName, true, DateTime.Today.AddDays(2));
        await second.SetUpperLamp(old.LampState, true);
        await first.SetLowerLamp(old.LampState, true);
        var result = Assert.IsType<SplitIlluminatedButton>(await first.GetByName(_data.SplitName));
        Assert.True(result.State.IsPressed);
        Assert.True(result.LampState.UpperIsLit);
        Assert.True(result.LampState.LowerIsLit);
        var single = Assert.IsType<SingleIlluminatedButton>(await second.GetByName(_data.SingleName));
        Assert.False(single.LampState.IsLit);
    }

    [Fact]
    public async Task DeleteByNameRemovesOnlyTheNamedButtonAndAllowsRepeatedCleanup()
    {
        await _data.CreateButtons(true, true, true);
        await using var scope = factory.Services.CreateAsyncScope();
        var repository = scope.ServiceProvider.GetRequiredService<IIlluminatedButtonRepository>();
        await repository.DeleteByName(_data.SingleName);
        await repository.DeleteByName(_data.SingleName);
        Assert.Null(await repository.GetByName(_data.SingleName));
        Assert.IsType<SplitIlluminatedButton>(await repository.GetByName(_data.SplitName));
        await repository.DeleteByName(_data.SplitName);
        Assert.Null(await repository.GetByName(_data.SplitName));
    }
}
