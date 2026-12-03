using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Traincrew_MultiATS_Server.Common.Models;
using Traincrew_MultiATS_Server.Data;
using Traincrew_MultiATS_Server.IT.Fixture;
using Traincrew_MultiATS_Server.Repositories.Route;

namespace Traincrew_MultiATS_Server.IT.Hubs;

[Collection("WebApplication")]
public class InterlockingRouteDataTest(WebApplicationFixture factory)
{
    [Fact]
    public async Task HubPublishesExistingRouteBindingsWithoutChangingOperationContracts()
    {
        await using var scope = factory.Services.CreateAsyncScope();
        var expected = await scope.ServiceProvider.GetRequiredService<IRouteRepository>().GetInterlockingRoutes();
        Assert.NotEmpty(expected);
        var (connection, hub) = factory.CreateInterlockingHub();
        await using (connection)
        {
            await connection.StartAsync(TestContext.Current.CancellationToken);
            var snapshot = await hub.SendData_Interlocking([]);
            Assert.Equal(expected.Count, snapshot.Routes.Count);
            Assert.Equal(expected.Select(Key).Order(), snapshot.Routes.Select(Key).Order());
            Assert.All(snapshot.Routes, route => Assert.Contains(route.LeverState, new[] { LCR.Left, LCR.Right }));
            Assert.NotEmpty(snapshot.PhysicalLevers);
            Assert.NotEmpty(snapshot.PhysicalButtons);
        }
    }

    [Fact]
    public async Task QueryKeepsSecuredUnsecuredAndMissingStateDistinct()
    {
        await using var scope = factory.Services.CreateAsyncScope();
        var context = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var repository = scope.ServiceProvider.GetRequiredService<IRouteRepository>();
        var cancellationToken = TestContext.Current.CancellationToken;
        await using var transaction = await context.Database.BeginTransactionAsync(cancellationToken);
        var binding = await context.RouteLeverDestinationButtons.FirstAsync(cancellationToken);
        var routeName = await context.Routes.Where(route => route.Id == binding.RouteId).Select(route => route.Name).SingleAsync(cancellationToken);
        foreach (var value in new[] { RaiseDrop.Drop, RaiseDrop.Raise })
        {
            await context.RouteStates.Where(state => state.Id == binding.RouteId)
                .ExecuteUpdateAsync(update => update.SetProperty(state => state.IsRouteSecured, value), cancellationToken);
            var routes = await repository.GetInterlockingRoutes();
            Assert.All(routes.Where(route => route.RouteName == routeName), route => Assert.Equal(value, route.IsRouteSecured));
        }
        await context.RouteStates.Where(state => state.Id == binding.RouteId).ExecuteDeleteAsync(cancellationToken);
        var missing = (await repository.GetInterlockingRoutes()).Where(route => route.RouteName == routeName).ToList();
        Assert.NotEmpty(missing);
        Assert.All(missing, route => Assert.Null(route.IsRouteSecured));
        await transaction.RollbackAsync(cancellationToken);
    }

    private static string Key(InterlockingRouteData route) => $"{route.RouteName}/{route.LeverName}/{route.LeverState}/{route.DestinationButtonName}";
}
