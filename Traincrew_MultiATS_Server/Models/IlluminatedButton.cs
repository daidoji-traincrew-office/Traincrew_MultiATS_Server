using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace Traincrew_MultiATS_Server.Models;

/// <summary>点灯式ボタンの共通定義。種類ごとの定義はTPTの子テーブルに保持する。</summary>
[Table("illuminated_button")]
public abstract class IlluminatedButton
{
    [Key]
    public required string Name { get; init; }
    public required string StationId { get; init; }
    public required IlluminatedButtonState State { get; init; }
}

[Table("single_illuminated_button")]
public sealed class SingleIlluminatedButton : IlluminatedButton
{
    public required SingleIlluminatedButtonLampState LampState { get; init; }
}

[Table("split_illuminated_button")]
public sealed class SplitIlluminatedButton : IlluminatedButton
{
    public required SplitIlluminatedButtonLampState LampState { get; init; }
}
