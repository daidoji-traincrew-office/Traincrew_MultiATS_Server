using Traincrew_MultiATS_Server.Models;

namespace Traincrew_MultiATS_Server.Repositories.IlluminatedButton;

/// <summary>共有DBの状態参照と列単位更新。灯更新には対応する状態型だけを渡せる。</summary>
public interface IIlluminatedButtonRepository
{
    Task<List<Models.IlluminatedButton>> GetAllWithState();
    Task<Models.IlluminatedButton?> GetByName(string name);
    Task<bool> SetPressed(string name, bool pressed, DateTime operatedAt);
    Task ResetPressedButtonsAsync(DateTime now);
    Task<bool> SetSingleLamp(SingleIlluminatedButtonState state, bool lit);
    Task<bool> SetUpperLamp(SplitIlluminatedButtonState state, bool lit);
    Task<bool> SetLowerLamp(SplitIlluminatedButtonState state, bool lit);
}
