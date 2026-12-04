using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Traincrew_MultiATS_Server.Common.Models;
using Traincrew_MultiATS_Server.Data;
using Traincrew_MultiATS_Server.IT.Fixture;
using Traincrew_MultiATS_Server.Models;
using Traincrew_MultiATS_Server.Repositories.Datetime;
using Traincrew_MultiATS_Server.Repositories.DestinationButton;
using Traincrew_MultiATS_Server.Repositories.General;
using Traincrew_MultiATS_Server.Repositories.IlluminatedButton;
using Traincrew_MultiATS_Server.Repositories.Lever;
using Traincrew_MultiATS_Server.Services;

namespace Traincrew_MultiATS_Server.IT.Service;

/// <summary>同じ「有効な定義から必要状態だけが欠けた」条件で、既存設備と新ボタンの配信境界を比較する。</summary>
[Collection("WebApplication")]
public class InterlockingMissingStateTest(WebApplicationFixture factory, ITestOutputHelper output) : IAsyncLifetime
{
    private readonly IlluminatedButtonTestData _data = new(factory, "IT_MissingState");

    public ValueTask InitializeAsync() => _data.InitializeAsync();
    public ValueTask DisposeAsync() => _data.DisposeAsync();

    [Theory]
    [InlineData("lever")]
    [InlineData("destination")]
    [InlineData("single")]
    [InlineData("split")]
    public async Task MissingRequiredStatePreventsTheWholeSnapshot(string equipment)
    {
        await _data.CreateButtons(true, true, false);
        await using var scope = factory.Services.CreateAsyncScope();
        var context = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var general = scope.ServiceProvider.GetRequiredService<IGeneralRepository>();
        var illuminated = scope.ServiceProvider.GetRequiredService<IIlluminatedButtonRepository>();
        var service = scope.ServiceProvider.GetRequiredService<IInterlockingService>();
        var cancellationToken = TestContext.Current.CancellationToken;
        // 既存CIのDB内だけで比較する。試験専用設備・状態欠落は他スコープにコミットせず必ず戻す。
        await using var transaction = await context.Database.BeginTransactionAsync(cancellationToken);
        try
        {
            const string leverName = "IT_MissingState_Lever";
            const string destinationName = "IT_MissingState_Destination";
            var stationId = (await illuminated.GetByName(_data.SingleName))!.StationId;
            var now = scope.ServiceProvider.GetRequiredService<IDateTimeRepository>().GetNow();
            var lever = new Lever
            {
                Name = leverName, StationId = stationId, Type = ObjectType.Lever,
                LeverType = LeverType.Route, LeverState = new() { IsReversed = LCR.Center }
            };
            await general.Add(lever, cancellationToken);
            await general.Add(new DestinationButton
            {
                Name = destinationName, StationId = stationId,
                DestinationButtonState = new() { Name = destinationName, IsRaised = RaiseDrop.Drop, OperatedAt = now.AddDays(-1) }
            }, cancellationToken);
            context.ChangeTracker.Clear();
            var complete = await service.SendData_Interlocking();
            Assert.Contains(complete.PhysicalLevers, item => item.Name == leverName);
            Assert.Contains(complete.PhysicalButtons, item => item.Name == destinationName);
            Assert.Contains(complete.IlluminatedButtons, item => item.Name == _data.SingleName);
            Assert.Contains(complete.IlluminatedButtons, item => item.Name == _data.SplitName);
            context.ChangeTracker.Clear();

            switch (equipment)
            {
                case "lever":
                    await context.Set<LeverState>().Where(state => state.Id == lever.Id).ExecuteDeleteAsync(cancellationToken);
                    output.WriteLine(context.Levers.Include(item => item.LeverState).ToQueryString());
                    var levers = await scope.ServiceProvider.GetRequiredService<ILeverRepository>().GetAllWithState();
                    Assert.Null(Assert.Single(levers, item => item.Name == leverName).LeverState);
                    await Assert.ThrowsAsync<NullReferenceException>(scope.ServiceProvider.GetRequiredService<ILeverService>().GetAllLeverData);
                    break;
                case "destination":
                    await context.DestinationButtonStates.Where(state => state.Name == destinationName).ExecuteDeleteAsync(cancellationToken);
                    output.WriteLine(context.DestinationButtons.Include(item => item.DestinationButtonState).ToQueryString());
                    var destinations = await scope.ServiceProvider.GetRequiredService<IDestinationButtonRepository>().GetAllWithState();
                    Assert.Null(Assert.Single(destinations, item => item.Name == destinationName).DestinationButtonState);
                    await Assert.ThrowsAsync<NullReferenceException>(scope.ServiceProvider.GetRequiredService<IDestinationButtonService>().GetAllButtonData);
                    break;
                default:
                    var name = equipment == "single" ? _data.SingleName : _data.SplitName;
                    await context.IlluminatedButtonStates.Where(state => state.Name == name).ExecuteDeleteAsync(cancellationToken);
                    Assert.True(await context.IlluminatedButtons.AnyAsync(item => item.Name == name, cancellationToken));
                    await Assert.ThrowsAsync<InvalidOperationException>(illuminated.GetAllWithState);
                    break;
            }
            var error = await Record.ExceptionAsync(service.SendData_Interlocking);
            if (equipment is "lever" or "destination")
            {
                Assert.IsType<NullReferenceException>(error);
            }
            else
            {
                Assert.IsType<InvalidOperationException>(error);
            }
            output.WriteLine($"{equipment}: definition remains; missing state prevents complete DataToInterlocking; {error.GetType().Name}");
        }
        finally
        {
            await transaction.RollbackAsync(cancellationToken);
        }
        // 状態を戻した後の次の取得は成功する。実時間のスケジューラー周期はこの試験では待たない。
        await using var recoveredScope = factory.Services.CreateAsyncScope();
        var recovered = await recoveredScope.ServiceProvider.GetRequiredService<IInterlockingService>().SendData_Interlocking();
        Assert.Contains(recovered.IlluminatedButtons, item => item.Name == _data.SingleName);
        Assert.Contains(recovered.IlluminatedButtons, item => item.Name == _data.SplitName);
    }
}
