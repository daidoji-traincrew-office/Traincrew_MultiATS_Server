using Microsoft.Extensions.DependencyInjection;
using Traincrew_MultiATS_Server.Models;
using Traincrew_MultiATS_Server.Repositories.Datetime;
using Traincrew_MultiATS_Server.Repositories.IlluminatedButton;
using Traincrew_MultiATS_Server.Repositories.Station;

namespace Traincrew_MultiATS_Server.IT.Fixture;

/// <summary>共有ITホストのDIを使う準備・後片付け。指定したテスト専用名だけを扱う。</summary>
public sealed class IlluminatedButtonTestData(WebApplicationFixture factory, string prefix) : IAsyncLifetime
{
    public string SingleName { get; } = prefix + "_Single";
    public string SplitName { get; } = prefix + "_Split";

    public ValueTask InitializeAsync() => CleanupAsync();
    public ValueTask DisposeAsync() => CleanupAsync();

    public async Task CreateButtons(bool singleLit, bool upperLit, bool lowerLit)
    {
        await using var scope = factory.Services.CreateAsyncScope();
        var repository = scope.ServiceProvider.GetRequiredService<IIlluminatedButtonRepository>();
        var stations = scope.ServiceProvider.GetRequiredService<IStationRepository>();
        var dateTimeRepository = scope.ServiceProvider.GetRequiredService<IDateTimeRepository>();
        var stationId = (await stations.GetWhereIsStation()).First().Id;
        await repository.Create(new SingleIlluminatedButton
        {
            Name = SingleName, StationId = stationId,
            State = new() { Name = SingleName, OperatedAt = dateTimeRepository.GetNow().AddDays(-1) },
            LampState = new() { Name = SingleName, IsLit = singleLit }
        });
        await repository.Create(new SplitIlluminatedButton
        {
            Name = SplitName, StationId = stationId,
            State = new() { Name = SplitName, OperatedAt = dateTimeRepository.GetNow().AddDays(-1) },
            LampState = new() { Name = SplitName, UpperIsLit = upperLit, LowerIsLit = lowerLit }
        });
    }

    private async ValueTask CleanupAsync()
    {
        await using var scope = factory.Services.CreateAsyncScope();
        var repository = scope.ServiceProvider.GetRequiredService<IIlluminatedButtonRepository>();
        await repository.DeleteByName(SingleName);
        await repository.DeleteByName(SplitName);
    }
}
