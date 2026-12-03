namespace Traincrew_MultiATS_Server.Common.Models;

/// <summary>既存てこ・着点の組合せと現在の進路確保状態。操作契約ではない。</summary>
public class InterlockingRouteData
{
    public string RouteName { get; init; } = "";
    public string LeverName { get; init; } = "";
    /// <summary>この進路を選ぶ物理てこの向き。Left=0、Right=2。</summary>
    public LCR LeverState { get; init; }
    public string? DestinationButtonName { get; init; }
    /// <summary>進路確保中かどうか。状態欠落時はnull。</summary>
    public RaiseDrop? IsRouteSecured { get; init; }
}
