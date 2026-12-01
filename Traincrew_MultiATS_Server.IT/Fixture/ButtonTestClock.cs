using Traincrew_MultiATS_Server.Repositories.Datetime;

namespace Traincrew_MultiATS_Server.IT.Fixture;

/// <summary>Hub操作と実スケジューラーから共有する、テスト用のサーバー時刻。</summary>
public sealed class ButtonTestClock : IDateTimeRepository
{
    private long _ticks = new DateTime(2026, 12, 1, 12, 0, 0).Ticks;
    public DateTime GetNow() => new(Interlocked.Read(ref _ticks));
    public void Advance(TimeSpan elapsed) => Interlocked.Add(ref _ticks, elapsed.Ticks);
}
