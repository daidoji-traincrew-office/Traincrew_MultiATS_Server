using Traincrew_MultiATS_Server.Common.Models;

namespace Traincrew_MultiATS_Server.Repositories.IlluminatedButton;

/// <summary>共有DBを使うため、Crewと連動プロセスから同じ状態を参照できる。</summary>
public interface IIlluminatedButtonRepository
{
    Task<List<Models.IlluminatedButton>> GetAllWithState();
    Task<Models.IlluminatedButton?> GetByName(string name);
    Task<bool> SetPressed(string name, bool pressed);
    Task<bool> SetLamp(string name, IlluminatedButtonLamp lamp, bool lit);
}
