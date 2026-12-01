using Traincrew_MultiATS_Server.Common.Models;
using Traincrew_MultiATS_Server.Models;
using Traincrew_MultiATS_Server.Repositories.IlluminatedButton;

namespace Traincrew_MultiATS_Server.Services;

/// <summary>操作・灯室更新・連動処理の参照口。実設備の登録は行わない。</summary>
public interface IIlluminatedButtonService
{
    Task<List<IlluminatedButtonData>> GetAllButtonData();
    Task<IlluminatedButtonData> GetState(string name);
    Task<IlluminatedButtonData> SetPressed(IlluminatedButtonOperation operation);
    Task<IlluminatedButtonData> SetLamp(string name, IlluminatedButtonLamp lamp, bool lit);
}

public class IlluminatedButtonService(IIlluminatedButtonRepository repository) : IIlluminatedButtonService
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
        if (!await repository.SetPressed(operation.Name, operation.IsPressed))
        {
            throw new ArgumentException("Invalid illuminated button name", nameof(operation));
        }
        return await GetState(operation.Name);
    }

    /// <summary>連動処理からのみ呼ぶ。灯室を一つだけ更新し、押下状態は保持する。</summary>
    public async Task<IlluminatedButtonData> SetLamp(string name, IlluminatedButtonLamp lamp, bool lit)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        if (!await repository.SetLamp(name, lamp, lit))
        {
            throw new ArgumentException("Invalid illuminated button name or lamp", nameof(lamp));
        }
        return await GetState(name);
    }

    private static IlluminatedButtonData ToData(IlluminatedButton button) => new()
    {
        Name = button.Name,
        Kind = button.Kind,
        IsPressed = button.IsPressed,
        IsLit = button.IsLit,
        UpperIsLit = button.UpperIsLit,
        LowerIsLit = button.LowerIsLit
    };
}
