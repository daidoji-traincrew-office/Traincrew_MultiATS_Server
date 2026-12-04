using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace Traincrew_MultiATS_Server.Models;

/// <summary>全種類共通の押下状態。灯状態は種類別の独立したテーブルに保持する。</summary>
[Table("illuminated_button_state")]
public sealed class IlluminatedButtonState
{
    [Key]
    public required string Name { get; init; }
    public bool IsPressed { get; set; }

    [Column(TypeName = "timestamp without time zone")]
    public DateTime OperatedAt { get; set; }
}

[Table("single_illuminated_button_lamp_state")]
public sealed class SingleIlluminatedButtonLampState
{
    [Key]
    public required string Name { get; init; }
    public bool IsLit { get; set; }
}

[Table("split_illuminated_button_lamp_state")]
public sealed class SplitIlluminatedButtonLampState
{
    [Key]
    public required string Name { get; init; }
    public bool UpperIsLit { get; set; }
    public bool LowerIsLit { get; set; }
}
