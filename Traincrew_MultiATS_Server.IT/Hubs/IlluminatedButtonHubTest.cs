using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http.Connections;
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
using Traincrew_MultiATS_Server.Repositories.Mutex;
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
        using var server = new TestServer(new WebHostBuilder().ConfigureServices(services =>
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
            services.AddSingleton<IIlluminatedButtonService>(service);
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
        await Assert.ThrowsAsync<Microsoft.AspNetCore.SignalR.HubException>(() => connection.InvokeAsync<IlluminatedButtonData>(
            nameof(IInterlockingHubContract.SetIlluminatedButtonState),
            new IlluminatedButtonOperation { Name = "unknown", IsPressed = true }, TestContext.Current.CancellationToken));
    }

    private sealed class TestAuthentication(IOptionsMonitor<AuthenticationSchemeOptions> options,
        ILoggerFactory logger, UrlEncoder encoder) : AuthenticationHandler<AuthenticationSchemeOptions>(options, logger, encoder)
    {
        protected override Task<AuthenticateResult> HandleAuthenticateAsync() => Task.FromResult(
            AuthenticateResult.Success(new(new(new ClaimsIdentity([new(ClaimTypes.Name, "test")], Scheme.Name)), Scheme.Name)));
    }
}
