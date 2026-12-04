using System.Text.Json;
using Moq;
using Traincrew_MultiATS_Server.Common.Models;
using Traincrew_MultiATS_Server.Models;
using Traincrew_MultiATS_Server.Repositories.Datetime;
using Traincrew_MultiATS_Server.Repositories.IlluminatedButton;
using Traincrew_MultiATS_Server.Services;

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
        var state = Split("split", upper, lower);
        var repository = RepositoryFor(state);
        var service = new IlluminatedButtonService(repository.Object, Mock.Of<IDateTimeRepository>());
        repository.Setup(mock => mock.SetPressed(state.Name, It.IsAny<bool>(), It.IsAny<DateTime>()))
            .Callback<string, bool, DateTime>((_, pressed, _) => state.State.IsPressed = pressed).ReturnsAsync(true);
        foreach (var pressed in new[] { true, false })
        {
            var result = await service.SetPressed(new() { Name = state.Name, IsPressed = pressed });
            Assert.Equal(pressed, result.IsPressed);
            Assert.Equal(upper, result.UpperIsLit);
            Assert.Equal(lower, result.LowerIsLit);
            Assert.Null(result.IsLit);
        }
        repository.Verify(mock => mock.SetSingleLamp(It.IsAny<SingleIlluminatedButtonLampState>(), It.IsAny<bool>()), Times.Never);
        repository.Verify(mock => mock.SetUpperLamp(It.IsAny<SplitIlluminatedButtonLampState>(), It.IsAny<bool>()), Times.Never);
        repository.Verify(mock => mock.SetLowerLamp(It.IsAny<SplitIlluminatedButtonLampState>(), It.IsAny<bool>()), Times.Never);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task SingleLampRemainsIndependentThroughPressAndRelease(bool lit)
    {
        var state = Single("single", lit);
        var repository = RepositoryFor(state);
        var service = new IlluminatedButtonService(repository.Object, Mock.Of<IDateTimeRepository>());
        repository.Setup(mock => mock.SetPressed(state.Name, It.IsAny<bool>(), It.IsAny<DateTime>()))
            .Callback<string, bool, DateTime>((_, pressed, _) => state.State.IsPressed = pressed).ReturnsAsync(true);
        foreach (var pressed in new[] { true, false })
        {
            var result = await service.SetPressed(new() { Name = state.Name, IsPressed = pressed });
            Assert.Equal(pressed, result.IsPressed);
            Assert.Equal(lit, result.IsLit);
            Assert.Null(result.UpperIsLit);
            Assert.Null(result.LowerIsLit);
        }
    }

    [Theory]
    [InlineData(IlluminatedButtonLamp.Single)]
    [InlineData(IlluminatedButtonLamp.Upper)]
    [InlineData(IlluminatedButtonLamp.Lower)]
    public async Task LampUpdateDispatchesToOnlyTheMatchingTypedRepositoryMethod(IlluminatedButtonLamp lamp)
    {
        IlluminatedButton state = lamp == IlluminatedButtonLamp.Single
            ? Single("button", pressed: true)
            : Split("button", pressed: true);
        var repository = RepositoryFor(state);
        if (state is SingleIlluminatedButton single)
        {
            repository.Setup(mock => mock.SetSingleLamp(single.LampState, true)).Callback(() => single.LampState.IsLit = true).ReturnsAsync(true);
        }
        else if (state is SplitIlluminatedButton split)
        {
            if (lamp == IlluminatedButtonLamp.Upper)
            {
                repository.Setup(mock => mock.SetUpperLamp(split.LampState, true)).Callback(() => split.LampState.UpperIsLit = true).ReturnsAsync(true);
            }
            else
            {
                repository.Setup(mock => mock.SetLowerLamp(split.LampState, true)).Callback(() => split.LampState.LowerIsLit = true).ReturnsAsync(true);
            }
        }
        var result = await new IlluminatedButtonService(repository.Object, Mock.Of<IDateTimeRepository>()).SetLamp(state.Name, lamp, true);
        Assert.True(result.IsPressed);
        Assert.Equal(lamp == IlluminatedButtonLamp.Single ? true : null, result.IsLit);
        Assert.Equal(lamp == IlluminatedButtonLamp.Single ? null : lamp == IlluminatedButtonLamp.Upper, result.UpperIsLit);
        Assert.Equal(lamp == IlluminatedButtonLamp.Single ? null : lamp == IlluminatedButtonLamp.Lower, result.LowerIsLit);
        repository.VerifyAll();
        repository.Verify(mock => mock.SetPressed(It.IsAny<string>(), It.IsAny<bool>(), It.IsAny<DateTime>()), Times.Never);
    }

    [Theory]
    [InlineData(IlluminatedButtonKind.Single, IlluminatedButtonLamp.Upper)]
    [InlineData(IlluminatedButtonKind.Single, IlluminatedButtonLamp.Lower)]
    [InlineData(IlluminatedButtonKind.Split, IlluminatedButtonLamp.Single)]
    public async Task WrongLampIsRejectedBeforeAnyRepositoryUpdate(IlluminatedButtonKind kind, IlluminatedButtonLamp lamp)
    {
        IlluminatedButton state = kind == IlluminatedButtonKind.Single
            ? Single("button")
            : Split("button");
        var repository = RepositoryFor(state);
        var error = await Assert.ThrowsAsync<ArgumentException>(() => new IlluminatedButtonService(repository.Object, Mock.Of<IDateTimeRepository>()).SetLamp(state.Name, lamp, true));
        Assert.Equal("lamp", error.ParamName);
        repository.Verify(mock => mock.GetByName(state.Name), Times.Once);
        repository.VerifyNoOtherCalls();
    }

    [Fact]
    public async Task UndefinedLampIsRejectedBeforeAnyRepositoryCall()
    {
        var repository = new Mock<IIlluminatedButtonRepository>(MockBehavior.Strict);
        await Assert.ThrowsAsync<ArgumentOutOfRangeException>(() => new IlluminatedButtonService(repository.Object, Mock.Of<IDateTimeRepository>()).SetLamp("test", (IlluminatedButtonLamp)99, true));
        repository.VerifyNoOtherCalls();
    }

    [Fact]
    public async Task MissingNameIsDistinguishedFromWrongLamp()
    {
        var repository = new Mock<IIlluminatedButtonRepository>(MockBehavior.Strict);
        repository.Setup(mock => mock.GetByName("missing")).ReturnsAsync((IlluminatedButton?)null);
        var error = await Assert.ThrowsAsync<ArgumentException>(() => new IlluminatedButtonService(repository.Object, Mock.Of<IDateTimeRepository>()).SetLamp("missing", IlluminatedButtonLamp.Single, true));
        Assert.Equal("name", error.ParamName);
        repository.VerifyAll();
    }

    [Fact]
    public async Task PressAndResetUseServerClockWithoutUpdatingLamps()
    {
        var now = new DateTime(2026, 12, 1, 12, 0, 0);
        var clock = new Mock<IDateTimeRepository>(MockBehavior.Strict);
        var resetAt = now.AddSeconds(2);
        clock.SetupSequence(mock => mock.GetNow()).Returns(now).Returns(resetAt);
        var state = Single("single", true);
        var repository = RepositoryFor(state);
        repository.Setup(mock => mock.SetPressed(state.Name, true, now)).ReturnsAsync(true);
        repository.Setup(mock => mock.ResetPressedButtonsAsync(resetAt)).Returns(Task.CompletedTask);
        var service = new IlluminatedButtonService(repository.Object, clock.Object);
        await service.SetPressed(new() { Name = state.Name, IsPressed = true });
        await service.ResetPressedButtonsAsync();
        repository.Verify(mock => mock.ResetPressedButtonsAsync(resetAt), Times.Once);
        repository.VerifyAll();
        repository.Verify(mock => mock.SetSingleLamp(It.IsAny<SingleIlluminatedButtonLampState>(), It.IsAny<bool>()), Times.Never);
    }

    [Fact]
    public async Task MissingPressNameIdentifiesTheNameProperty()
    {
        var repository = new Mock<IIlluminatedButtonRepository>(MockBehavior.Strict);
        repository.Setup(mock => mock.SetPressed("missing", true, It.IsAny<DateTime>())).ReturnsAsync(false);
        var service = new IlluminatedButtonService(repository.Object, Mock.Of<IDateTimeRepository>());
        var error = await Assert.ThrowsAsync<ArgumentException>(() => service.SetPressed(new() { Name = "missing", IsPressed = true }));
        Assert.Equal(nameof(IlluminatedButtonOperation.Name), error.ParamName);
        repository.VerifyAll();
    }

    [Fact]
    public async Task SuccessfulPressCanStillFailWhileReadingItsResponse()
    {
        var repository = new Mock<IIlluminatedButtonRepository>(MockBehavior.Strict);
        var written = false;
        var readError = new InvalidOperationException("definition changed after update");
        repository.Setup(mock => mock.SetPressed("button", true, It.IsAny<DateTime>()))
            .Callback(() => written = true).ReturnsAsync(true);
        repository.Setup(mock => mock.GetByName("button")).ThrowsAsync(readError);
        var service = new IlluminatedButtonService(repository.Object, Mock.Of<IDateTimeRepository>());

        var error = await Assert.ThrowsAsync<InvalidOperationException>(() => service.SetPressed(new() { Name = "button", IsPressed = true }));

        Assert.True(written);
        Assert.Same(readError, error);
        repository.VerifyAll();
        repository.Verify(mock => mock.SetPressed("button", true, It.IsAny<DateTime>()), Times.Once);
    }

    [Fact]
    public async Task LampUpdateMissKeepsItsExistingErrorCategory()
    {
        var state = Single("button");
        var repository = RepositoryFor(state);
        repository.Setup(mock => mock.SetSingleLamp(state.LampState, true)).ReturnsAsync(false);
        var service = new IlluminatedButtonService(repository.Object, Mock.Of<IDateTimeRepository>());

        var error = await Assert.ThrowsAsync<InvalidOperationException>(() => service.SetLamp("button", IlluminatedButtonLamp.Single, true));

        Assert.Equal("Illuminated button state changed or was removed during the update", error.Message);
        repository.Verify(mock => mock.GetByName("button"), Times.Once);
        repository.VerifyAll();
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
        using var data = JsonDocument.Parse(JsonSerializer.Serialize(DestinationButtonService.ToDestinationButtonData(original)));
        Assert.Equal(3, data.RootElement.EnumerateObject().Count());
        Assert.Equal((int)RaiseDrop.Drop, data.RootElement.GetProperty("IsRaised").GetInt32());
        Assert.Empty(new DataToInterlocking().IlluminatedButtons);
    }

    private static SingleIlluminatedButton Single(string name, bool lit = false, bool pressed = false) => new()
    {
        Name = name, StationId = "test", State = new() { Name = name, IsPressed = pressed },
        LampState = new() { Name = name, IsLit = lit }
    };

    private static SplitIlluminatedButton Split(string name, bool upper = false, bool lower = false, bool pressed = false) => new()
    {
        Name = name, StationId = "test", State = new() { Name = name, IsPressed = pressed },
        LampState = new() { Name = name, UpperIsLit = upper, LowerIsLit = lower }
    };

    private static Mock<IIlluminatedButtonRepository> RepositoryFor(IlluminatedButton button)
    {
        var repository = new Mock<IIlluminatedButtonRepository>(MockBehavior.Strict);
        repository.Setup(mock => mock.GetByName(button.Name)).ReturnsAsync(button);
        return repository;
    }
}
