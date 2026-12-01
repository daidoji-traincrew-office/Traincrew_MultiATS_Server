using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using Traincrew_MultiATS_Server.Common.Models;

namespace Traincrew_MultiATS_Server.Models;

/// <summary>点灯式ボタンの設備定義。可変状態は別テーブルで保持する。</summary>
[Table("illuminated_button")]
public class IlluminatedButton
{
    [Key]
    public required string Name { get; init; }
    public required string StationId { get; init; }
    public IlluminatedButtonKind Kind { get; init; }
    public required IlluminatedButtonState State { get; init; }
}
