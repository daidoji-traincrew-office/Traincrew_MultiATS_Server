using Microsoft.EntityFrameworkCore;
using Traincrew_MultiATS_Server.Common.Models;
using Traincrew_MultiATS_Server.Data;

namespace Traincrew_MultiATS_Server.Repositories.IlluminatedButton;

/// <summary>更新対象の列だけを書き換え、別プロセスの押下・灯室更新を上書きしない。</summary>
public class IlluminatedButtonRepository(ApplicationDbContext context) : IIlluminatedButtonRepository
{
    public Task<List<Models.IlluminatedButton>> GetAllWithState() =>
        context.IlluminatedButtons.AsNoTracking().ToListAsync();

    public Task<Models.IlluminatedButton?> GetByName(string name) =>
        context.IlluminatedButtons.AsNoTracking().SingleOrDefaultAsync(button => button.Name == name);

    public async Task<bool> SetPressed(string name, bool pressed) =>
        await context.IlluminatedButtons.Where(button => button.Name == name)
            .ExecuteUpdateAsync(update => update.SetProperty(button => button.IsPressed, pressed)) == 1;

    public async Task<bool> SetLamp(string name, IlluminatedButtonLamp lamp, bool lit)
    {
        var buttons = context.IlluminatedButtons.Where(button => button.Name == name);
        var changed = lamp switch
        {
            IlluminatedButtonLamp.Single => await buttons.Where(button => button.Kind == IlluminatedButtonKind.Single)
                .ExecuteUpdateAsync(update => update.SetProperty(button => button.IsLit, lit)),
            IlluminatedButtonLamp.Upper => await buttons.Where(button => button.Kind == IlluminatedButtonKind.Split)
                .ExecuteUpdateAsync(update => update.SetProperty(button => button.UpperIsLit, lit)),
            IlluminatedButtonLamp.Lower => await buttons.Where(button => button.Kind == IlluminatedButtonKind.Split)
                .ExecuteUpdateAsync(update => update.SetProperty(button => button.LowerIsLit, lit)),
            _ => throw new ArgumentOutOfRangeException(nameof(lamp))
        };
        return changed == 1;
    }
}
