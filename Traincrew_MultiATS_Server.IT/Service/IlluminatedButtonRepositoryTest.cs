using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using Microsoft.Extensions.DependencyInjection;
using Traincrew_MultiATS_Server.Common.Models;
using Traincrew_MultiATS_Server.Data;
using Traincrew_MultiATS_Server.IT.Fixture;
using Traincrew_MultiATS_Server.IT.TestUtilities;
using Traincrew_MultiATS_Server.Models;
using Traincrew_MultiATS_Server.Repositories.Datetime;
using Traincrew_MultiATS_Server.Repositories.IlluminatedButton;
using Traincrew_MultiATS_Server.Services;

namespace Traincrew_MultiATS_Server.IT.Service;

[Collection("WebApplication")]
public class IlluminatedButtonRepositoryTest(WebApplicationFixture factory) : IAsyncLifetime
{
    private readonly IlluminatedButtonTestData _data = new(factory, "IT_IlluminatedButton_Repository");

    public ValueTask InitializeAsync() => _data.InitializeAsync();
    public ValueTask DisposeAsync() => _data.DisposeAsync();

    private DateTime GetNow()
    {
        using var scope = factory.Services.CreateScope();
        return scope.ServiceProvider.GetRequiredService<IDateTimeRepository>().GetNow();
    }

    [Fact]
    public async Task RegistrationPreservesTypesLampsAndPreviousDayOperationTime()
    {
        var before = GetNow().AddDays(-1).AddTicks(-10);
        await _data.CreateButtons(true, false, true);
        var after = GetNow().AddDays(-1);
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
        // 共有ホストの実時計による復帰と競合しない未来時刻を使い、実時間の経過を待たずに判定する。
        var now = GetNow().Date.AddDays(2);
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
        await first.SetPressed(_data.SplitName, true, GetNow().Date.AddDays(2));
        await second.SetUpperLamp(old.LampState, true);
        await first.SetLowerLamp(old.LampState, true);
        var result = Assert.IsType<SplitIlluminatedButton>(await first.GetByName(_data.SplitName));
        Assert.True(result.State.IsPressed);
        Assert.True(result.LampState.UpperIsLit);
        Assert.True(result.LampState.LowerIsLit);
        var single = Assert.IsType<SingleIlluminatedButton>(await second.GetByName(_data.SingleName));
        Assert.False(single.LampState.IsLit);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task PressAndReleaseUseTwoDatabaseCommands(bool split)
    {
        await _data.CreateButtons(true, true, false);
        await using var scope = factory.Services.CreateAsyncScope();
        var service = scope.ServiceProvider.GetRequiredService<IIlluminatedButtonService>();
        var context = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var name = split ? _data.SplitName : _data.SingleName;
        foreach (var pressed in new[] { true, false, true, false })
        {
            using var counter = new DbCommandCounter(context);
            var result = await service.SetPressed(new() { Name = name, IsPressed = pressed });
            // EF/Npgsql更新時に往復が増えていないかを検知する。速度の保証や通信契約ではない。
            Assert.Equal(2, counter.Count);
            Assert.Equal(pressed, result.IsPressed);
            Assert.Equal(split ? IlluminatedButtonKind.Split : IlluminatedButtonKind.Single, result.Kind);
            Assert.Equal(split ? null : true, result.IsLit);
            Assert.Equal(split ? true : null, result.UpperIsLit);
            Assert.Equal(split ? false : null, result.LowerIsLit);
        }
    }

    [Theory]
    [InlineData(false, false)]
    [InlineData(false, true)]
    [InlineData(true, false)]
    [InlineData(true, true)]
    public async Task MissingLampRejectsPressAndReleaseWithoutChangingStoredState(bool split, bool pressed)
    {
        await _data.CreateButtons(true, true, true);
        await using var scope = factory.Services.CreateAsyncScope();
        var repository = scope.ServiceProvider.GetRequiredService<IIlluminatedButtonRepository>();
        var name = split ? _data.SplitName : _data.SingleName;
        var original = await repository.GetByName(name);
        Assert.NotNull(original);
        await repository.DeleteByName(name);
        // 新しい更新条件の回帰試験に必要な状態欠落だけを、既存の登録経路で用意する。
        var operatedAt = GetNow().Date.AddDays(2);
        var state = new IlluminatedButtonState { Name = name, IsPressed = !pressed, OperatedAt = operatedAt };
        IlluminatedButton incomplete = split
            ? new SplitIlluminatedButton { Name = name, StationId = original.StationId, State = state, LampState = null! }
            : new SingleIlluminatedButton { Name = name, StationId = original.StationId, State = state, LampState = null! };
        await repository.Create(incomplete);
        var service = scope.ServiceProvider.GetRequiredService<IIlluminatedButtonService>();

        await Assert.ThrowsAsync<InvalidOperationException>(() => service.SetPressed(new() { Name = name, IsPressed = pressed }));

        // 不整合の全体参照は拒否されるため、変更されていないことだけをDBの状態列で確かめる。
        var context = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var stored = await context.IlluminatedButtonStates.AsNoTracking().SingleAsync(button => button.Name == name, TestContext.Current.CancellationToken);
        Assert.Equal(!pressed, stored.IsPressed);
        Assert.Equal(operatedAt, stored.OperatedAt);
    }

    [Fact]
    public async Task CompleteDefinitionsAreReadAndValidatedInOneCommand()
    {
        await _data.CreateButtons(true, false, true);
        await using var scope = factory.Services.CreateAsyncScope();
        var repository = scope.ServiceProvider.GetRequiredService<IIlluminatedButtonRepository>();
        var context = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        using (var counter = new DbCommandCounter(context))
        {
            var buttons = await repository.GetAllWithState();
            Assert.Equal(1, counter.Count);
            var single = Assert.IsType<SingleIlluminatedButton>(Assert.Single(buttons, button => button.Name == _data.SingleName));
            var split = Assert.IsType<SplitIlluminatedButton>(Assert.Single(buttons, button => button.Name == _data.SplitName));
            Assert.True(single.LampState.IsLit);
            Assert.False(split.LampState.UpperIsLit);
            Assert.True(split.LampState.LowerIsLit);
        }
        using (var counter = new DbCommandCounter(context))
        {
            Assert.IsType<SingleIlluminatedButton>(await repository.GetByName(_data.SingleName));
            Assert.Equal(1, counter.Count);
        }
    }

    [Fact]
    public async Task SyntheticThirtyTwoButtonsStillUseOneReadAndTwoPressCommands()
    {
        await _data.CreateButtons(true, true, true);
        await using var scope = factory.Services.CreateAsyncScope();
        var context = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var repository = scope.ServiceProvider.GetRequiredService<IIlluminatedButtonRepository>();
        var service = scope.ServiceProvider.GetRequiredService<IIlluminatedButtonService>();
        var template = await repository.GetByName(_data.SingleName);
        Assert.NotNull(template);
        var cancellationToken = TestContext.Current.CancellationToken;
        await using var transaction = await context.Database.BeginTransactionAsync(cancellationToken);
        const string prefix = "IT_IlluminatedButton_Synthetic_";
        try
        {
            for (var index = 0; index < 32; index++)
            {
                var name = prefix + index;
                var state = new IlluminatedButtonState { Name = name, OperatedAt = GetNow().AddDays(-1) };
                IlluminatedButton button = index % 2 == 0
                    ? new SingleIlluminatedButton { Name = name, StationId = template.StationId, State = state, LampState = new() { Name = name, IsLit = true } }
                    : new SplitIlluminatedButton { Name = name, StationId = template.StationId, State = state, LampState = new() { Name = name, UpperIsLit = true, LowerIsLit = false } };
                await repository.Create(button);
            }
            using (var counter = new DbCommandCounter(context))
            {
                var buttons = await repository.GetAllWithState();
                Assert.Equal(32, buttons.Count(button => button.Name.StartsWith(prefix, StringComparison.Ordinal)));
                Assert.Equal(1, counter.Count);
            }
            foreach (var name in new[] { prefix + "0", prefix + "1" })
            {
                using var counter = new DbCommandCounter(context);
                var result = await service.SetPressed(new() { Name = name, IsPressed = true });
                Assert.True(result.IsPressed);
                Assert.Equal(2, counter.Count);
            }
        }
        finally
        {
            await transaction.RollbackAsync(cancellationToken);
        }
    }

    [Theory]
    [InlineData("no_child")]
    [InlineData("both_children")]
    [InlineData("no_press")]
    [InlineData("no_single_lamp")]
    [InlineData("no_split_lamp")]
    public async Task MalformedDefinitionsCannotDisappearOrBecomeOneTypeDuringRead(string defect)
    {
        await _data.CreateButtons(true, true, true);
        await using var scope = factory.Services.CreateAsyncScope();
        var context = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var repository = scope.ServiceProvider.GetRequiredService<IIlluminatedButtonRepository>();
        var cancellationToken = TestContext.Current.CancellationToken;
        // 通常データの準備・清掃はDIリポジトリ。異常形への変更はこのトランザクション内に隔離し必ず戻す。
        await using var transaction = await context.Database.BeginTransactionAsync(cancellationToken);
        var options = new DbContextOptionsBuilder<IlluminatedButtonDefinitionTables>()
            .UseNpgsql(context.Database.GetDbConnection()).Options;
        await using var tables = new IlluminatedButtonDefinitionTables(options);
        await tables.Database.UseTransactionAsync(transaction.GetDbTransaction(), cancellationToken);
        var name = defect == "no_split_lamp" ? _data.SplitName : _data.SingleName;
        try
        {
            switch (defect)
            {
                case "no_child":
                    await context.Set<SingleIlluminatedButtonLampState>().Where(row => row.Name == name).ExecuteDeleteAsync(cancellationToken);
                    await tables.Set<IlluminatedButtonDefinitionTables.SingleDefinitionRow>().Where(row => row.Name == name).ExecuteDeleteAsync(cancellationToken);
                    break;
                case "both_children":
                    tables.Add(new IlluminatedButtonDefinitionTables.SplitDefinitionRow { Name = name });
                    await tables.SaveChangesAsync(cancellationToken);
                    context.Add(new SplitIlluminatedButtonLampState { Name = name, UpperIsLit = true, LowerIsLit = true });
                    await context.SaveChangesAsync(cancellationToken);
                    break;
                case "no_press":
                    await context.IlluminatedButtonStates.Where(row => row.Name == name).ExecuteDeleteAsync(cancellationToken);
                    break;
                case "no_single_lamp":
                    await context.Set<SingleIlluminatedButtonLampState>().Where(row => row.Name == name).ExecuteDeleteAsync(cancellationToken);
                    break;
                case "no_split_lamp":
                    await context.Set<SplitIlluminatedButtonLampState>().Where(row => row.Name == name).ExecuteDeleteAsync(cancellationToken);
                    break;
            }
            Assert.Equal(name, await context.IlluminatedButtons.Where(button => button.Name == name)
                .Select(button => button.Name).SingleAsync(cancellationToken));
            using (var counter = new DbCommandCounter(context))
            {
                await Assert.ThrowsAsync<InvalidOperationException>(() => repository.GetByName(name));
                Assert.Equal(1, counter.Count);
            }
            using (var counter = new DbCommandCounter(context))
            {
                await Assert.ThrowsAsync<InvalidOperationException>(repository.GetAllWithState);
                Assert.Equal(1, counter.Count);
            }
            var service = scope.ServiceProvider.GetRequiredService<IInterlockingService>();
            var error = await Assert.ThrowsAsync<InvalidOperationException>(service.SendData_Interlocking);
            Assert.Equal("Illuminated button definition or state is incomplete or ambiguous", error.Message);
        }
        finally
        {
            await transaction.RollbackAsync(cancellationToken);
        }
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
