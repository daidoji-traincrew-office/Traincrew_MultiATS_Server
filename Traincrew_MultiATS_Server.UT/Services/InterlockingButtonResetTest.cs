using Microsoft.Extensions.DependencyInjection;
using Moq;
using Traincrew_MultiATS_Server.Repositories.Mutex;
using Traincrew_MultiATS_Server.Services;
using Traincrew_MultiATS_Server.UT.TestHelpers;

namespace Traincrew_MultiATS_Server.UT.Services;

public class InterlockingButtonResetTest
{
    [Theory]
    [InlineData(false, false)]
    [InlineData(true, false)]
    [InlineData(false, true)]
    [InlineData(true, true)]
    public async Task BothResetsAreAttemptedAndAllFailuresRemainObservable(bool destinationFails, bool illuminatedFails)
    {
        var destinationError = new InvalidOperationException("destination reset failed");
        var illuminatedError = new InvalidOperationException("illuminated reset failed");
        List<string> calls = [];
        var destination = new Mock<IDestinationButtonService>(MockBehavior.Strict);
        var illuminated = new Mock<IIlluminatedButtonService>(MockBehavior.Strict);
        destination.Setup(service => service.ResetRaisedButtonsAsync())
            .Callback(() => calls.Add("destination"))
            .Returns(() => destinationFails ? Task.FromException(destinationError) : Task.CompletedTask);
        illuminated.Setup(service => service.ResetPressedButtonsAsync())
            .Callback(() => calls.Add("illuminated"))
            .Returns(() => illuminatedFails ? Task.FromException(illuminatedError) : Task.CompletedTask);
        var mutex = new MutexRepository();
        var services = new ServiceCollection();
        services.AddAllMocks();
        services.ReplaceMock(destination);
        services.ReplaceMock(illuminated);
        services.AddSingleton<IMutexRepository>(mutex);
        services.UseRealService<IInterlockingService, InterlockingService>();
        await using var provider = services.BuildServiceProvider();
        var service = provider.GetRequiredService<IInterlockingService>();

        var error = await Record.ExceptionAsync(service.ResetRaisedButtonsAsync);

        Assert.Equal(["destination", "illuminated"], calls);
        if (destinationFails && illuminatedFails)
        {
            var aggregate = Assert.IsType<AggregateException>(error);
            Assert.Equal([destinationError, illuminatedError], aggregate.InnerExceptions);
        }
        else if (destinationFails || illuminatedFails)
        {
            Assert.Same(destinationFails ? destinationError : illuminatedError, error);
        }
        else
        {
            Assert.Null(error);
        }
        // 例外時も同じmutexを解放し、次周期と操作を妨げない。
        var cancellationToken = TestContext.Current.CancellationToken;
        await using var acquired = await mutex.AcquireAsync(nameof(InterlockingService), cancellationToken)
            .WaitAsync(TimeSpan.FromSeconds(1), cancellationToken);
        destination.VerifyAll();
        illuminated.VerifyAll();
    }
}
