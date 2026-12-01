using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Traincrew_MultiATS_Server.Common.Models;
using Traincrew_MultiATS_Server.Data;
using Traincrew_MultiATS_Server.Models;
using Traincrew_MultiATS_Server.Repositories.IlluminatedButton;
using Traincrew_MultiATS_Server.Services;
using System.Text.Json;

namespace Traincrew_MultiATS_Server.UT.Services;

public class IlluminatedButtonTest
{
    [Theory]
    [InlineData(false, false)]
    [InlineData(false, true)]
    [InlineData(true, false)]
    [InlineData(true, true)]
    public async Task SplitLampsRemainIndependentThroughPressAndRelease(bool upper, bool lower)
    {
        await using var fixture = await Fixture.Create();
        var service = fixture.Service;
        await service.SetLamp("split", IlluminatedButtonLamp.Upper, upper);
        await service.SetLamp("split", IlluminatedButtonLamp.Lower, lower);
        foreach (var pressed in new[] { true, false })
        {
            var result = await service.SetPressed(new() { Name = "split", IsPressed = pressed });
            Assert.Equal(pressed, result.IsPressed);
            Assert.Equal(upper, result.UpperIsLit);
            Assert.Equal(lower, result.LowerIsLit);
            Assert.Null(result.IsLit);
            Assert.Equal(result.UpperIsLit, (await service.GetState("split")).UpperIsLit);
            Assert.Equal(result.LowerIsLit, (await service.GetState("split")).LowerIsLit);
        }
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task SingleLampDoesNotFollowPress(bool lit)
    {
        await using var fixture = await Fixture.Create();
        await fixture.Service.SetLamp("single", IlluminatedButtonLamp.Single, lit);
        foreach (var pressed in new[] { true, false })
        {
            var result = await fixture.Service.SetPressed(new() { Name = "single", IsPressed = pressed });
            Assert.Equal(pressed, result.IsPressed);
            Assert.Equal(lit, result.IsLit);
            Assert.Null(result.UpperIsLit);
            Assert.Null(result.LowerIsLit);
        }
    }

    [Fact]
    public async Task SeparateContextsUpdateOnlyTheirOwnColumns()
    {
        await using var fixture = await Fixture.Create();
        await using var other = new ButtonContext(fixture.Options);
        var otherService = new IlluminatedButtonService(new IlluminatedButtonRepository(other));
        // A stale tracked entity must not overwrite a subsequent update from another process.
        await other.IlluminatedButtons.AsTracking().SingleAsync(button => button.Name == "split", TestContext.Current.CancellationToken);
        await fixture.Service.SetPressed(new() { Name = "split", IsPressed = true });
        await otherService.SetLamp("split", IlluminatedButtonLamp.Upper, true);
        var result = await fixture.Service.SetLamp("split", IlluminatedButtonLamp.Lower, true);
        Assert.True(result.IsPressed);
        Assert.True(result.UpperIsLit);
        Assert.True(result.LowerIsLit);
        Assert.False((await otherService.GetState("single")).IsPressed);
    }

    [Fact]
    public async Task InvalidNamesAndLampChannelsAreRejectedWithoutRegisteringButtons()
    {
        await using var fixture = await Fixture.Create();
        await Assert.ThrowsAsync<ArgumentException>(() => fixture.Service.SetPressed(new() { Name = "unknown", IsPressed = true }));
        await Assert.ThrowsAsync<ArgumentException>(() => fixture.Service.SetLamp("single", IlluminatedButtonLamp.Upper, true));
        await Assert.ThrowsAsync<ArgumentException>(() => fixture.Service.SetLamp("split", IlluminatedButtonLamp.Single, true));
        await Assert.ThrowsAsync<ArgumentOutOfRangeException>(() => fixture.Service.SetLamp("split", (IlluminatedButtonLamp)99, true));
        Assert.Equal(2, (await fixture.Service.GetAllButtonData()).Count);
        Assert.False((await fixture.Service.GetState("single")).IsLit);
        Assert.False((await fixture.Service.GetState("split")).UpperIsLit);
    }

    [Fact]
    public void OperationCannotCarryLampChangesAndRequiresPressedState()
    {
        var operation = JsonSerializer.Deserialize<IlluminatedButtonOperation>("""{"Name":"single","IsPressed":true,"IsLit":false}""")!;
        Assert.True(operation.IsPressed);
        Assert.DoesNotContain("IsLit", JsonSerializer.Serialize(operation));
        Assert.Throws<JsonException>(() => JsonSerializer.Deserialize<IlluminatedButtonOperation>("""{"Name":"single"}"""));
    }

    [Fact]
    public void ExistingDestinationButtonContractIsUnchanged()
    {
        var original = new DestinationButtonState { Name = "legacy", IsRaised = RaiseDrop.Drop, OperatedAt = new(2026, 1, 1) };
        var json = JsonSerializer.Serialize(DestinationButtonService.ToDestinationButtonData(original));
        using var data = JsonDocument.Parse(json);
        Assert.Equal(3, data.RootElement.EnumerateObject().Count());
        Assert.Equal((int)RaiseDrop.Drop, data.RootElement.GetProperty("IsRaised").GetInt32());
        Assert.Empty(new DataToInterlocking().IlluminatedButtons);
    }

    // Isolate the new table so relational UPDATE behavior runs on Linux without production DB access.
    internal sealed class ButtonContext(DbContextOptions<ApplicationDbContext> options) : ApplicationDbContext(options)
    {
        protected override void OnModelCreating(ModelBuilder modelBuilder)
        {
            foreach (var entity in modelBuilder.Model.GetEntityTypes()
                         .Where(entity => entity.ClrType != typeof(IlluminatedButton)).ToList())
            {
                modelBuilder.Ignore(entity.ClrType);
            }
            modelBuilder.Entity<IlluminatedButton>();
        }
    }

    internal sealed class Fixture(SqliteConnection connection, ButtonContext context, DbContextOptions<ApplicationDbContext> options) : IAsyncDisposable
    {
        public DbContextOptions<ApplicationDbContext> Options { get; } = options;
        public IlluminatedButtonService Service { get; } = new(new IlluminatedButtonRepository(context));

        public static async Task<Fixture> Create()
        {
            var connection = new SqliteConnection("Data Source=:memory:");
            await connection.OpenAsync();
            var options = new DbContextOptionsBuilder<ApplicationDbContext>().UseSqlite(connection).Options;
            var context = new ButtonContext(options);
            await context.Database.EnsureCreatedAsync();
            context.IlluminatedButtons.AddRange(
                new() { Name = "single", StationId = "test", Kind = IlluminatedButtonKind.Single, IsLit = false },
                new() { Name = "split", StationId = "test", Kind = IlluminatedButtonKind.Split, UpperIsLit = false, LowerIsLit = false });
            await context.SaveChangesAsync();
            return new(connection, context, options);
        }

        public async ValueTask DisposeAsync()
        {
            await context.DisposeAsync();
            await connection.DisposeAsync();
        }
    }
}
