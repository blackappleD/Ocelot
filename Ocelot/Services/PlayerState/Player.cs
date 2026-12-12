using System.Numerics;
using Dalamud.Game.ClientState.Conditions;
using Dalamud.Game.ClientState.Objects.SubKinds;
using Dalamud.Plugin.Services;
using Lumina.Excel.Sheets;
using DalamudPlayerState = FFXIVClientStructs.FFXIV.Client.Game.UI.PlayerState;

namespace Ocelot.Services.PlayerState;

public class Player(
    IPlayerState state,
    IObjectTable objects,
    ICondition condition,
    IDataManager data
) : IPlayer
{
    private const float MeleeRange = 3.5f;

    private const float RangedRange = 25f;

    private bool IsAvailable => PlayerCharacter != null;

    public IPlayerState State { get; } = state;

    public Vector3 Position => PlayerCharacter?.Position ?? Vector3.Zero;

    public ICondition Conditions { get; } = condition;

    public IPlayerCharacter? PlayerCharacter => objects.LocalPlayer;

    public ClassJob? GetClassJob()
    {
        // LocalPlayer can show the phantom job; PlayerState has the real one.
        if (State.IsLoaded && State.ClassJob.RowId != 0)
        {
            return State.ClassJob.Value;
        }

        unsafe
        {
            var playerState = DalamudPlayerState.Instance();
            if (playerState != null)
            {
                byte jobId = playerState->CurrentClassJobId;
                if (jobId != 0
                    && data.GameData.GetExcelSheet<ClassJob>()?.TryGetRow(jobId, out ClassJob job) == true)
                {
                    return job;
                }
            }
        }

        if (PlayerCharacter?.ClassJob is { RowId: not 0 } local
            && local.Value.Role is >= 1 and <= 5)
        {
            return local.Value;
        }

        return null;
    }

    public Vector3 GetPosition() => IsAvailable ? PlayerCharacter!.Position : Vector3.Zero;

    public bool IsMounted() => Conditions[ConditionFlag.Mounted];

    public bool IsCasting() =>
        Conditions[ConditionFlag.Casting] || Conditions[ConditionFlag.Casting87];

    public bool IsBetweenAreas() =>
        Conditions[ConditionFlag.BetweenAreas] || Conditions[ConditionFlag.BetweenAreas51];

    public float GetAttackRange() => IsMelee() ? MeleeRange : RangedRange;

    public bool IsMelee() =>
        GetClassJob() is { } job
        && (job.Role is 1 or 2 || job.RowId is 38 or 40); // DNC, SGE

    public bool IsTank() => GetClassJob()?.Role == 1;

    public bool IsMeleeDps() => GetClassJob()?.Role == 2;
}
