using Traincrew_MultiATS_Server.Models;

namespace Traincrew_MultiATS_Server.Repositories.IlluminatedButton;

/// <summary>共有DBの状態参照と列単位更新。灯更新には対応する状態型だけを渡せる。</summary>
public interface IIlluminatedButtonRepository
{
    /// <summary>定義・共通押下状態・種類別灯状態をまとめて登録する。</summary>
    Task Create(Models.IlluminatedButton button);
    /// <summary>指定名の定義と従属状態だけを削除する。未登録名は何もしない。</summary>
    Task DeleteByName(string name);
    Task<List<Models.IlluminatedButton>> GetAllWithState();
    Task<Models.IlluminatedButton?> GetByName(string name);
    Task<bool> SetPressed(string name, bool pressed, DateTime operatedAt);
    Task ResetPressedButtonsAsync(DateTime now);
    Task<bool> SetSingleLamp(SingleIlluminatedButtonLampState state, bool lit);
    Task<bool> SetUpperLamp(SplitIlluminatedButtonLampState state, bool lit);
    Task<bool> SetLowerLamp(SplitIlluminatedButtonLampState state, bool lit);
}
