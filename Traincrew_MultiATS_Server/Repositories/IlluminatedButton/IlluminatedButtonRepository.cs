using Microsoft.EntityFrameworkCore;
using Traincrew_MultiATS_Server.Data;
using Traincrew_MultiATS_Server.Models;

namespace Traincrew_MultiATS_Server.Repositories.IlluminatedButton;

/// <summary>可変状態の対象列だけを更新し、別プロセスの更新を上書きしない。</summary>
public class IlluminatedButtonRepository(ApplicationDbContext context) : IIlluminatedButtonRepository
{
    private IQueryable<Models.IlluminatedButton> WithState() => context.IlluminatedButtons.AsNoTracking()
        .Include(button => button.State)
        .Include(button => ((SingleIlluminatedButton)button).LampState)
        .Include(button => ((SplitIlluminatedButton)button).LampState);

    public async Task Create(Models.IlluminatedButton button)
    {
        context.IlluminatedButtons.Add(button);
        await context.SaveChangesAsync();
    }

    public async Task DeleteByName(string name)
    {
        var button = await WithState().SingleOrDefaultAsync(button => button.Name == name);
        if (button == null)
        {
            return;
        }
        context.IlluminatedButtons.Remove(button);
        await context.SaveChangesAsync();
    }

    public async Task<List<Models.IlluminatedButton>> GetAllWithState()
    {
        await ValidateDefinitions(context.IlluminatedButtons);
        return await WithState().ToListAsync();
    }

    public async Task<Models.IlluminatedButton?> GetByName(string name)
    {
        await ValidateDefinitions(context.IlluminatedButtons.Where(button => button.Name == name));
        return await WithState().SingleOrDefaultAsync(button => button.Name == name);
    }

    // TPTの兄弟テーブルの排他と従属状態の存在はマスター側の責務。
    // 不正なマスターを一方の型として黙って実体化せず、参照・操作を拒否する。
    private async Task ValidateDefinitions(IQueryable<Models.IlluminatedButton> buttons)
    {
        var invalid = await buttons.Select(button => new
        {
            Single = context.Set<SingleIlluminatedButton>().Any(single => single.Name == button.Name),
            Split = context.Set<SplitIlluminatedButton>().Any(split => split.Name == button.Name),
            Press = context.IlluminatedButtonStates.Any(state => state.Name == button.Name),
            SingleLamp = context.Set<SingleIlluminatedButtonLampState>().Any(state => state.Name == button.Name),
            SplitLamp = context.Set<SplitIlluminatedButtonLampState>().Any(state => state.Name == button.Name)
        }).AnyAsync(button => button.Single == button.Split || !button.Press
            || (button.Single && !button.SingleLamp) || (button.Split && !button.SplitLamp));
        if (invalid)
        {
            throw new InvalidOperationException("Illuminated button definition or state is incomplete or ambiguous");
        }
    }

    public async Task<bool> SetPressed(string name, bool pressed, DateTime operatedAt)
    {
        // 検査と更新を同じSQLで行う。不整合を更新してから応答側の検査で拒否してはいけない。
        var changed = await context.IlluminatedButtonStates
            .Where(state => state.Name == name)
            .Where(state =>
                (context.Set<SingleIlluminatedButton>().Any(button => button.Name == state.Name)
                 && !context.Set<SplitIlluminatedButton>().Any(button => button.Name == state.Name)
                 && context.Set<SingleIlluminatedButtonLampState>().Any(lamp => lamp.Name == state.Name))
                || (context.Set<SplitIlluminatedButton>().Any(button => button.Name == state.Name)
                    && !context.Set<SingleIlluminatedButton>().Any(button => button.Name == state.Name)
                    && context.Set<SplitIlluminatedButtonLampState>().Any(lamp => lamp.Name == state.Name)))
            .ExecuteUpdateAsync(update => update.SetProperty(state => state.IsPressed, pressed)
                .SetProperty(state => state.OperatedAt, operatedAt));
        if (changed == 0)
        {
            // 既存のエラー分類を維持する。不整合は例外、未登録名はfalse。
            await ValidateDefinitions(context.IlluminatedButtons.Where(button => button.Name == name));
        }
        return changed == 1;
    }

    public async Task ResetPressedButtonsAsync(DateTime now)
    {
        var cutoff = now.AddSeconds(-Constants.Constants.DestinationButtonAutoDropDelay);
        await context.IlluminatedButtonStates
            .Where(state => state.IsPressed && state.OperatedAt < cutoff)
            .ExecuteUpdateAsync(update => update.SetProperty(state => state.IsPressed, false)
                .SetProperty(state => state.OperatedAt, now));
    }

    public async Task<bool> SetSingleLamp(SingleIlluminatedButtonLampState state, bool lit) =>
        await context.Set<SingleIlluminatedButtonLampState>()
            .Where(current => current.Name == state.Name)
            .ExecuteUpdateAsync(update => update.SetProperty(current => current.IsLit, lit)) == 1;

    public async Task<bool> SetUpperLamp(SplitIlluminatedButtonLampState state, bool lit) =>
        await context.Set<SplitIlluminatedButtonLampState>()
            .Where(current => current.Name == state.Name)
            .ExecuteUpdateAsync(update => update.SetProperty(current => current.UpperIsLit, lit)) == 1;

    public async Task<bool> SetLowerLamp(SplitIlluminatedButtonLampState state, bool lit) =>
        await context.Set<SplitIlluminatedButtonLampState>()
            .Where(current => current.Name == state.Name)
            .ExecuteUpdateAsync(update => update.SetProperty(current => current.LowerIsLit, lit)) == 1;
}
