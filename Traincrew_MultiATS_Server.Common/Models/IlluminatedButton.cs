namespace Traincrew_MultiATS_Server.Common.Models;

/// <summary>角型点灯式ボタンの灯室構成。既存着点ボタンとは別の設備。</summary>
public enum IlluminatedButtonKind { Single = 0, Split = 1 }

/// <summary>連動処理から個別指定する灯室。</summary>
public enum IlluminatedButtonLamp { Single = 0, Upper = 1, Lower = 2 }

/// <summary>押下・解放の要求。ランプ状態はクライアントから受け付けない。</summary>
public sealed class IlluminatedButtonOperation
{
    public required string Name { get; init; }
    public required bool IsPressed { get; init; }
}

/// <summary>押下と各灯室の独立した状態。存在しない灯室はnull。</summary>
public sealed class IlluminatedButtonData
{
    public required string Name { get; init; }
    public IlluminatedButtonKind Kind { get; init; }
    public bool IsPressed { get; init; }
    public bool? IsLit { get; init; }
    public bool? UpperIsLit { get; init; }
    public bool? LowerIsLit { get; init; }
}
