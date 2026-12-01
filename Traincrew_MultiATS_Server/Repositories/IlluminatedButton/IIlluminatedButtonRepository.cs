using Traincrew_MultiATS_Server.Models;
using ButtonDefinition = Traincrew_MultiATS_Server.Models.IlluminatedButton;

namespace Traincrew_MultiATS_Server.Repositories.IlluminatedButton;

/// <summary>共有DBの状態参照と列単位更新。灯更新には対応する状態型だけを渡せる。</summary>
public interface IIlluminatedButtonRepository
{
    /// <summary>現在はITの準備用。定義と状態をまとめて保存する低水準APIで、運用マスターの検証・取り込み口ではない。</summary>
    Task Create(ButtonDefinition button);
    /// <summary>現在はITの清掃用。指定名と現在の従属状態だけを削除する。関連追加時は削除対象も見直す。未登録名は何もしない。</summary>
    Task DeleteByName(string name);
    Task<List<ButtonDefinition>> GetAllWithState();
    Task<ButtonDefinition?> GetByName(string name);
    Task<bool> SetPressed(string name, bool pressed, DateTime operatedAt);
    Task ResetPressedButtonsAsync(DateTime now);
    Task<bool> SetSingleLamp(SingleIlluminatedButtonLampState state, bool lit);
    Task<bool> SetUpperLamp(SplitIlluminatedButtonLampState state, bool lit);
    Task<bool> SetLowerLamp(SplitIlluminatedButtonLampState state, bool lit);
}
