using Microsoft.AspNetCore.SignalR;
using Traincrew_MultiATS_Server.Common.Models;
using Traincrew_MultiATS_Server.IT.Fixture;

namespace Traincrew_MultiATS_Server.IT.Hubs;

[Collection("WebApplication")]
public class IlluminatedButtonHubTest(WebApplicationFixture factory) : IAsyncLifetime
{
    private readonly IlluminatedButtonTestData _data = new(factory, "IT_IlluminatedButton_Hub");

    public ValueTask InitializeAsync() => _data.InitializeAsync();
    public ValueTask DisposeAsync() => _data.DisposeAsync();

    [Theory]
    [InlineData(IlluminatedButtonKind.Single, false, false)]
    [InlineData(IlluminatedButtonKind.Single, true, false)]
    [InlineData(IlluminatedButtonKind.Split, false, false)]
    [InlineData(IlluminatedButtonKind.Split, false, true)]
    [InlineData(IlluminatedButtonKind.Split, true, false)]
    [InlineData(IlluminatedButtonKind.Split, true, true)]
    public async Task HubPressReleaseAndReconnectPreserveLampsAndStateData(IlluminatedButtonKind kind, bool firstLamp, bool lower)
    {
        await _data.CreateButtons(firstLamp, firstLamp, lower);
        var name = kind == IlluminatedButtonKind.Single ? _data.SingleName : _data.SplitName;
        var (connection, hub) = factory.CreateInterlockingHub();
        await using (connection)
        {
            await connection.StartAsync(TestContext.Current.CancellationToken);
            foreach (var pressed in new[] { true, false, true })
            {
                var response = await hub.SetIlluminatedButtonState(new() { Name = name, IsPressed = pressed });
                Assert.Equal(pressed, response.IsPressed);
                AssertLamps(response, name, kind, firstLamp, lower);
            }
            // 解放を送らず切断する。復帰時刻は待たず、再接続後の明示解放を確認する。
            await connection.StopAsync(TestContext.Current.CancellationToken);
            await connection.StartAsync(TestContext.Current.CancellationToken);
            var released = await hub.SetIlluminatedButtonState(new() { Name = name, IsPressed = false });
            Assert.False(released.IsPressed);
            AssertLamps(released, name, kind, firstLamp, lower);

            var snapshot = await hub.SendData_Interlocking([]);
            var single = Assert.Single(snapshot.IlluminatedButtons, button => button.Name == _data.SingleName);
            var split = Assert.Single(snapshot.IlluminatedButtons, button => button.Name == _data.SplitName);
            Assert.False(single.IsPressed);
            Assert.False(split.IsPressed);
            AssertLamps(single, _data.SingleName, IlluminatedButtonKind.Single, firstLamp, lower);
            AssertLamps(split, _data.SplitName, IlluminatedButtonKind.Split, firstLamp, lower);
            Assert.DoesNotContain(snapshot.PhysicalButtons, button => button.Name == name);
        }
    }

    [Fact]
    public async Task HubRejectsUnregisteredTestName()
    {
        var (connection, hub) = factory.CreateInterlockingHub();
        await using (connection)
        {
            await connection.StartAsync(TestContext.Current.CancellationToken);
            await Assert.ThrowsAsync<HubException>(() => hub.SetIlluminatedButtonState(
                new() { Name = _data.SingleName, IsPressed = true }));
        }
    }

    private static void AssertLamps(IlluminatedButtonData data, string name, IlluminatedButtonKind kind, bool firstLamp, bool lower)
    {
        Assert.Equal(name, data.Name);
        Assert.Equal(kind, data.Kind);
        Assert.Equal(kind == IlluminatedButtonKind.Single ? firstLamp : null, data.IsLit);
        Assert.Equal(kind == IlluminatedButtonKind.Split ? firstLamp : null, data.UpperIsLit);
        Assert.Equal(kind == IlluminatedButtonKind.Split ? lower : null, data.LowerIsLit);
    }
}
