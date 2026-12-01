using Traincrew_MultiATS_Server.Common.Models;
using Traincrew_MultiATS_Server.Models;
using Traincrew_MultiATS_Server.Repositories.Datetime;
using Traincrew_MultiATS_Server.Repositories.IlluminatedButton;

namespace Traincrew_MultiATS_Server.Services;

/// <summary>操作・灯室更新・連動処理の参照口。実設備の登録は行わない。</summary>
public interface IIlluminatedButtonService
{
    Task<List<IlluminatedButtonData>> GetAllButtonData();
    Task<IlluminatedButtonData> GetState(string name);
    Task<IlluminatedButtonData> SetPressed(IlluminatedButtonOperation operation);
    Task ResetPressedButtonsAsync();
    Task<IlluminatedButtonData> SetLamp(string name, IlluminatedButtonLamp lamp, bool lit);
}

public class IlluminatedButtonService(IIlluminatedButtonRepository repository, IDateTimeRepository dateTimeRepository) : IIlluminatedButtonService
{
    public async Task<List<IlluminatedButtonData>> GetAllButtonData() =>
        (await repository.GetAllWithState()).Select(ToData).ToList();

    public async Task<IlluminatedButtonData> GetState(string name)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        var button = await repository.GetByName(name) ?? throw new ArgumentException("Invalid illuminated button name", nameof(name));
        return ToData(button);
    }

    public async Task<IlluminatedButtonData> SetPressed(IlluminatedButtonOperation operation)
    {
        ArgumentNullException.ThrowIfNull(operation);
        ArgumentException.ThrowIfNullOrWhiteSpace(operation.Name);
        if (!await repository.SetPressed(operation.Name, operation.IsPressed, dateTimeRepository.GetNow()))
        {
            throw new ArgumentException("Invalid illuminated button name", nameof(operation.Name));
        }
        return await GetState(operation.Name);
    }

    /// <summary>着点ボタンと同じ周期から呼び、1秒超過した押下だけを戻す。呼出元で連動mutexを取得する。</summary>
    public Task ResetPressedButtonsAsync() => repository.ResetPressedButtonsAsync(dateTimeRepository.GetNow());

    /// <summary>連動処理からのみ呼ぶ。灯室を一つだけ更新し、押下状態は保持する。</summary>
    public async Task<IlluminatedButtonData> SetLamp(string name, IlluminatedButtonLamp lamp, bool lit)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        if (!Enum.IsDefined(lamp))
        {
            throw new ArgumentOutOfRangeException(nameof(lamp));
        }
        var button = await repository.GetByName(name) ?? throw new ArgumentException("Invalid illuminated button name", nameof(name));
        // 名前の解決後、状態の型を確認してから対応するUPDATEだけを呼び出す。
        var changed = (button.State, lamp) switch
        {
            (SingleIlluminatedButtonState state, IlluminatedButtonLamp.Single) => await repository.SetSingleLamp(state, lit),
            (SplitIlluminatedButtonState state, IlluminatedButtonLamp.Upper) => await repository.SetUpperLamp(state, lit),
            (SplitIlluminatedButtonState state, IlluminatedButtonLamp.Lower) => await repository.SetLowerLamp(state, lit),
            _ => throw new ArgumentException("Lamp does not belong to this illuminated button kind", nameof(lamp))
        };
        if (!changed)
        {
            throw new InvalidOperationException("Illuminated button state changed or was removed during the update");
        }
        return await GetState(name);
    }

    private static IlluminatedButtonData ToData(IlluminatedButton button) => new()
    {
        Name = button.Name,
        Kind = button.Kind,
        IsPressed = button.State.IsPressed,
        IsLit = (button.State as SingleIlluminatedButtonState)?.IsLit,
        UpperIsLit = (button.State as SplitIlluminatedButtonState)?.UpperIsLit,
        LowerIsLit = (button.State as SplitIlluminatedButtonState)?.LowerIsLit
    };
}
