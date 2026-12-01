using Microsoft.EntityFrameworkCore;
using Traincrew_MultiATS_Server.Data;
using Traincrew_MultiATS_Server.Models;

namespace Traincrew_MultiATS_Server.Repositories.IlluminatedButton;

/// <summary>可変状態の対象列だけを更新し、別プロセスの更新を上書きしない。</summary>
public class IlluminatedButtonRepository(ApplicationDbContext context) : IIlluminatedButtonRepository
{
    public Task<List<Models.IlluminatedButton>> GetAllWithState() =>
        context.IlluminatedButtons.AsNoTracking().Include(button => button.State).ToListAsync();

    public Task<Models.IlluminatedButton?> GetByName(string name) =>
        context.IlluminatedButtons.AsNoTracking().Include(button => button.State)
            .SingleOrDefaultAsync(button => button.Name == name);

    public async Task<bool> SetPressed(string name, bool pressed, DateTime operatedAt) =>
        await context.IlluminatedButtonStates.Where(state => state.Name == name)
            .ExecuteUpdateAsync(update => update.SetProperty(state => state.IsPressed, pressed)
                .SetProperty(state => state.OperatedAt, operatedAt)) == 1;

    public async Task ResetPressedButtonsAsync(DateTime now)
    {
        var cutoff = now.AddSeconds(-Constants.Constants.DestinationButtonAutoDropDelay);
        await context.IlluminatedButtonStates
            .Where(state => state.IsPressed && state.OperatedAt < cutoff)
            .ExecuteUpdateAsync(update => update.SetProperty(state => state.IsPressed, false)
                .SetProperty(state => state.OperatedAt, now));
    }

    public async Task<bool> SetSingleLamp(SingleIlluminatedButtonState state, bool lit) =>
        await context.IlluminatedButtonStates.OfType<SingleIlluminatedButtonState>()
            .Where(current => current.Name == state.Name)
            .ExecuteUpdateAsync(update => update.SetProperty(current => current.IsLit, lit)) == 1;

    public async Task<bool> SetUpperLamp(SplitIlluminatedButtonState state, bool lit) =>
        await context.IlluminatedButtonStates.OfType<SplitIlluminatedButtonState>()
            .Where(current => current.Name == state.Name)
            .ExecuteUpdateAsync(update => update.SetProperty(current => current.UpperIsLit, lit)) == 1;

    public async Task<bool> SetLowerLamp(SplitIlluminatedButtonState state, bool lit) =>
        await context.IlluminatedButtonStates.OfType<SplitIlluminatedButtonState>()
            .Where(current => current.Name == state.Name)
            .ExecuteUpdateAsync(update => update.SetProperty(current => current.LowerIsLit, lit)) == 1;
}
