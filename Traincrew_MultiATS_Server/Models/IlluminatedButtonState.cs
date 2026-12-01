using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using Traincrew_MultiATS_Server.Common.Models;

namespace Traincrew_MultiATS_Server.Models;

/// <summary>押下状態の共通部分。灯室は具象型で区別する。</summary>
[Table("illuminated_button_state")]
public abstract class IlluminatedButtonState(IlluminatedButtonKind kind)
{
    [Key]
    public required string Name { get; init; }
    public IlluminatedButtonKind Kind { get; private set; } = kind;
    public bool IsPressed { get; set; }

    [Column(TypeName = "timestamp without time zone")]
    public DateTime OperatedAt { get; set; }
}

/// <summary>単灯状態。上灯・下灯のプロパティは持たない。</summary>
public sealed class SingleIlluminatedButtonState() : IlluminatedButtonState(IlluminatedButtonKind.Single)
{
    public bool IsLit { get; set; }
}

/// <summary>上下分割状態。上下それぞれ独立した灯室を持つ。</summary>
public sealed class SplitIlluminatedButtonState() : IlluminatedButtonState(IlluminatedButtonKind.Split)
{
    public bool UpperIsLit { get; set; }
    public bool LowerIsLit { get; set; }
}
