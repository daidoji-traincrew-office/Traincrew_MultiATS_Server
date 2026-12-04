namespace Traincrew_MultiATS_Server.Constants;

public static class Constants
{
    // 着点ボタンを自動で圧下解除するまでの秒数
    public const double DestinationButtonAutoDropDelay = 1;

    // 着点と同じ復帰仕様を意図して共用する。独立した仕様へ変更する場合はこの別名を分離する。
    public const double IlluminatedButtonAutoReleaseDelay = DestinationButtonAutoDropDelay;
}