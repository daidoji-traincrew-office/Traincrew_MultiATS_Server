using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http.Connections;
using Microsoft.AspNetCore.SignalR;
using Microsoft.AspNetCore.SignalR.Client;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Moq;
using OpenIddict.Validation.AspNetCore;
using System.Security.Claims;
using System.Text.Encodings.Web;
using Traincrew_MultiATS_Server.Common.Contract;
using Traincrew_MultiATS_Server.Common.Models;
using Traincrew_MultiATS_Server.Hubs;
using Traincrew_MultiATS_Server.IT.Fixture;
using Traincrew_MultiATS_Server.Repositories.Datetime;
using Traincrew_MultiATS_Server.Repositories.IlluminatedButton;
using Traincrew_MultiATS_Server.Repositories.Mutex;
using Traincrew_MultiATS_Server.Scheduler;
using Traincrew_MultiATS_Server.Repositories.Station;
using Traincrew_MultiATS_Server.Services;

namespace Traincrew_MultiATS_Server.IT.Hubs;

[Collection("IlluminatedButtons")]
public class IlluminatedButtonHubTest(IlluminatedButtonDatabase database)
{
    [Fact]
    public async Task RealHubAndFacadeAcceptPressReleaseWithoutChangingLamps()
    {
        await database.ResetButtons();
        await using var context = database.CreateContext();
        var service = database.CreateService(context);
        await service.SetLamp("split", IlluminatedButtonLamp.Upper, true);
        using var server = CreateServer(new DateTimeRepository());
        var handler = server.CreateHandler();
        await using var connection = new HubConnectionBuilder().WithUrl("http://localhost/hub/interlocking", options =>
        {
            options.Transports = HttpTransportType.LongPolling;
            options.HttpMessageHandlerFactory = _ => handler;
        }).Build();
        await connection.StartAsync(TestContext.Current.CancellationToken);
        foreach (var pressed in new[] { true, false })
        {
            var response = await connection.InvokeAsync<IlluminatedButtonData>(
                nameof(IInterlockingHubContract.SetIlluminatedButtonState),
                new IlluminatedButtonOperation { Name = "split", IsPressed = pressed }, TestContext.Current.CancellationToken);
            Assert.Equal(pressed, response.IsPressed);
            Assert.True(response.UpperIsLit);
            Assert.False(response.LowerIsLit);
        }
        await Assert.ThrowsAsync<HubException>(() => connection.InvokeAsync<IlluminatedButtonData>(
            nameof(IInterlockingHubContract.SetIlluminatedButtonState),
            new IlluminatedButtonOperation { Name = "unknown", IsPressed = true }, TestContext.Current.CancellationToken));
    }

    [Theory]
    [InlineData("single", false, false)]
    [InlineData("single", true, false)]
    [InlineData("split", false, false)]
    [InlineData("split", false, true)]
    [InlineData("split", true, false)]
    [InlineData("split", true, true)]
    public async Task SchedulerRecoversDisconnectedPressAndSupportsReleaseAndRepress(string name, bool firstLamp, bool lower)
    {
        await database.ResetButtons();
        await using var context = database.CreateContext();
        var service = database.CreateService(context);
        await service.SetLamp(name, name == "single" ? IlluminatedButtonLamp.Single : IlluminatedButtonLamp.Upper, firstLamp);
        if (name == "split")
        {
            await service.SetLamp(name, IlluminatedButtonLamp.Lower, lower);
        }
        var clock = new ButtonTestClock();
        using var server = CreateServer(clock);
        var handler = server.CreateHandler();
        await using var connection = new HubConnectionBuilder().WithUrl("http://localhost/hub/interlocking", options =>
        {
            options.Transports = HttpTransportType.LongPolling;
            options.HttpMessageHandlerFactory = _ => handler;
        }).Build();
        var scheduler = new DestinationButtonScheduler(server.Services.GetRequiredService<IServiceScopeFactory>());
        try
        {
            await connection.StartAsync(TestContext.Current.CancellationToken);
            Assert.True((await Press(connection, true)).IsPressed);
            // 解放メッセージを送らず切断する。クライアントの生存に依存しない復帰を実周期で検証する。
            await connection.StopAsync(TestContext.Current.CancellationToken);
            clock.Advance(TimeSpan.FromSeconds(2));
            await WaitForReset();

            await connection.StartAsync(TestContext.Current.CancellationToken);
            Assert.True((await Press(connection, true)).IsPressed);
            Assert.False((await Press(connection, false)).IsPressed);
            Assert.True((await Press(connection, true)).IsPressed);
            clock.Advance(TimeSpan.FromMilliseconds(800));
            Assert.True((await Press(connection, true)).IsPressed);
            clock.Advance(TimeSpan.FromMilliseconds(300));
            await Task.Delay(650, TestContext.Current.CancellationToken);
            Assert.True((await service.GetState(name)).IsPressed);
            clock.Advance(TimeSpan.FromSeconds(1));
            await WaitForReset();
        }
        finally
        {
            await scheduler.Stop();
        }
        return;

        async Task<IlluminatedButtonData> Press(HubConnection client, bool pressed)
        {
            var result = await client.InvokeAsync<IlluminatedButtonData>(
                nameof(IInterlockingHubContract.SetIlluminatedButtonState),
                new IlluminatedButtonOperation { Name = name, IsPressed = pressed }, TestContext.Current.CancellationToken);
            AssertLamps(result);
            return result;
        }

        async Task WaitForReset()
        {
            var deadline = DateTime.UtcNow.AddSeconds(10);
            while ((await service.GetState(name)).IsPressed && DateTime.UtcNow < deadline)
            {
                await Task.Delay(25, TestContext.Current.CancellationToken);
            }
            var result = await service.GetState(name);
            Assert.False(result.IsPressed);
            AssertLamps(result);
        }

        void AssertLamps(IlluminatedButtonData result)
        {
            Assert.Equal(name == "single" ? firstLamp : null, result.IsLit);
            Assert.Equal(name == "split" ? firstLamp : null, result.UpperIsLit);
            Assert.Equal(name == "split" ? lower : null, result.LowerIsLit);
        }
    }

    private TestServer CreateServer(IDateTimeRepository clock)
    {
        return new(new WebHostBuilder().ConfigureServices(services =>
        {
            services.AddRouting();
            services.AddSignalR();
            services.AddSingleton(Mock.Of<IStationRepository>());
            services.AddSingleton(Mock.Of<ILeverService>());
            services.AddSingleton(Mock.Of<IDestinationButtonService>());
            services.AddSingleton(Mock.Of<IDirectionSelfControlLeverService>());
            services.AddSingleton(Mock.Of<IRouteCentralControlLeverService>());
            services.AddSingleton(Mock.Of<ITrackCircuitService>());
            services.AddSingleton(Mock.Of<ITtcStationControlService>());
            services.AddSingleton(Mock.Of<ISwitchingMachineService>());
            services.AddSingleton(Mock.Of<IDirectionRouteService>());
            services.AddSingleton(Mock.Of<IServerService>());
            services.AddScoped(_ => database.CreateContext());
            services.AddScoped<IIlluminatedButtonRepository, IlluminatedButtonRepository>();
            services.AddScoped<IIlluminatedButtonService, IlluminatedButtonService>();
            services.AddSingleton(clock);
            services.AddSingleton<IMutexRepository, MutexRepository>();
            services.AddScoped<IInterlockingService, InterlockingService>();
            services.AddAuthentication(OpenIddictValidationAspNetCoreDefaults.AuthenticationScheme)
                .AddScheme<AuthenticationSchemeOptions, TestAuthentication>(OpenIddictValidationAspNetCoreDefaults.AuthenticationScheme, _ => { });
            services.AddAuthorization(options => options.AddPolicy("InterlockingPolicy", policy => policy.RequireAuthenticatedUser()));
        }).Configure(app =>
        {
            app.UseRouting();
            app.UseAuthentication();
            app.UseAuthorization();
            app.UseEndpoints(endpoints => endpoints.MapHub<InterlockingHub>("/hub/interlocking"));
        }));
    }

    private sealed class TestAuthentication(IOptionsMonitor<AuthenticationSchemeOptions> options,
        ILoggerFactory logger, UrlEncoder encoder) : AuthenticationHandler<AuthenticationSchemeOptions>(options, logger, encoder)
    {
        protected override Task<AuthenticateResult> HandleAuthenticateAsync() => Task.FromResult(
            AuthenticateResult.Success(new(new(new ClaimsIdentity([new(ClaimTypes.Name, "test")], Scheme.Name)), Scheme.Name)));
    }
}
