using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using Traincrew_MultiATS_Server.Common.Models;

namespace Traincrew_MultiATS_Server.Models;

/// <summary>点灯式ボタンの定義と状態。登録・灯室の構成変更はマスター整備時に行う。</summary>
[Table("illuminated_button")]
public class IlluminatedButton
{
    [Key]
    public required string Name { get; init; }
    public required string StationId { get; init; }
    public IlluminatedButtonKind Kind { get; init; }
    public bool IsPressed { get; set; }
    public bool? IsLit { get; set; }
    public bool? UpperIsLit { get; set; }
    public bool? LowerIsLit { get; set; }
}
