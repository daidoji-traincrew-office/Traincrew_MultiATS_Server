using Microsoft.EntityFrameworkCore;
using Traincrew_MultiATS_Server.Data;
using Traincrew_MultiATS_Server.Models;
using ButtonDefinition = Traincrew_MultiATS_Server.Models.IlluminatedButton;

namespace Traincrew_MultiATS_Server.Repositories.IlluminatedButton;

/// <summary>可変状態の対象列だけを更新し、別プロセスの更新を上書きしない。</summary>
public class IlluminatedButtonRepository(ApplicationDbContext context) : IIlluminatedButtonRepository
{
    private IQueryable<ButtonDefinition> WithState() => context.IlluminatedButtons.AsNoTracking()
        .Include(button => button.State)
        .Include(button => ((SingleIlluminatedButton)button).LampState)
        .Include(button => ((SplitIlluminatedButton)button).LampState);

    public async Task Create(ButtonDefinition button)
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

    public async Task<List<ButtonDefinition>> GetAllWithState()
    {
        var rows = await ReadSnapshots(context.IlluminatedButtons).ToListAsync();
        return rows.Select(ToDefinition).ToList();
    }

    public async Task<ButtonDefinition?> GetByName(string name)
    {
        var row = await ReadSnapshots(context.IlluminatedButtons.Where(button => button.Name == name)).SingleOrDefaultAsync();
        return row == null ? null : ToDefinition(row);
    }

    // 抽象TPTを先に実体化しない。子なし／両子も親の行として残し、同じSELECTの結果で検査する。
    private IQueryable<ButtonSnapshot> ReadSnapshots(IQueryable<ButtonDefinition> buttons) =>
        buttons.AsNoTracking().AsSingleQuery().Select(button => new ButtonSnapshot
        {
            Name = button.Name,
            StationId = button.StationId,
            Single = context.Set<SingleIlluminatedButton>().Any(single => single.Name == button.Name),
            Split = context.Set<SplitIlluminatedButton>().Any(split => split.Name == button.Name),
            State = context.IlluminatedButtonStates.FirstOrDefault(state => state.Name == button.Name),
            SingleLamp = context.Set<SingleIlluminatedButtonLampState>().FirstOrDefault(state => state.Name == button.Name),
            SplitLamp = context.Set<SplitIlluminatedButtonLampState>().FirstOrDefault(state => state.Name == button.Name)
        });

    private static ButtonDefinition ToDefinition(ButtonSnapshot row)
    {
        // ValidateDefinitionsとSetPressedも同じ条件を保つ: 子が一方だけ、押下状態と対応する灯状態が存在すること。
        // ここは取得結果、前者は更新0件時の分類、後者は不整合を更新しないSQL条件。変更時は3か所と異常形のITを照合する。
        if (row.Single == row.Split || row is { State: null }
            or { Single: true, SingleLamp: null } or { Split: true, SplitLamp: null })
        {
            throw new InvalidOperationException("Illuminated button definition or state is incomplete or ambiguous");
        }
        return row.Single
            ? new SingleIlluminatedButton { Name = row.Name, StationId = row.StationId, State = row.State, LampState = row.SingleLamp! }
            : new SplitIlluminatedButton { Name = row.Name, StationId = row.StationId, State = row.State, LampState = row.SplitLamp! };
    }

    private sealed class ButtonSnapshot
    {
        public required string Name { get; init; }
        public required string StationId { get; init; }
        public bool Single { get; init; }
        public bool Split { get; init; }
        public IlluminatedButtonState? State { get; init; }
        public SingleIlluminatedButtonLampState? SingleLamp { get; init; }
        public SplitIlluminatedButtonLampState? SplitLamp { get; init; }
    }

    // TPTの兄弟テーブルの排他と従属状態の存在はマスター側の責務。
    // 不正なマスターを一方の型として黙って実体化せず、参照・操作を拒否する。
    // ToDefinitionと同じ条件をSQLで判定する。SetPressedの更新0件を不整合と未登録に分類するために使う。
    private async Task ValidateDefinitions(IQueryable<ButtonDefinition> buttons)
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
        // ToDefinition/ValidateDefinitionsと同じ条件。押下状態の存在はUPDATE対象自体が保証し、子の排他と灯の存在をWHEREで保証する。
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
        var cutoff = now.AddSeconds(-Constants.Constants.IlluminatedButtonAutoReleaseDelay);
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
