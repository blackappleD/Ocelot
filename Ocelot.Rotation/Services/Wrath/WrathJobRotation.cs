using Dalamud.Plugin;
using Ocelot.Services.Logger;
using WrathCombo.API;
using WrathCombo.API.Enum;

namespace Ocelot.Rotation.Services.Wrath;

public sealed class WrathJobRotation(
    IDalamudPluginInterface pluginInterface,
    OcelotPlugin plugin,
    ILogger<WrathJobRotation> logger) : IJobRotationBackend, IDisposable
{
    private const int MaxOccultRetries = 10;

    private DateTime nextOccultRetryUtc;

    private DateTime nextLeaseTouchUtc;

    private int occultRetries;

    private bool occultSynced;

    private bool loggedOccultFailure;

    public static readonly IReadOnlySet<string> BuiltInOccultOptionsLeftOff = new HashSet<string>(StringComparer.Ordinal)
    {
        "Phantom_Chemist_OccultElixir",
        // Wrath can't limit this one yet; turned on, it spams Toad.
        "Phantom_BlackMage_OccultToad",
    };

    private readonly Lock gate = new();

    private Lazy<Guid?> lease = NewLease(pluginInterface, plugin);

    private bool farmingDefaultsApplied;

    private HashSet<string> occultOptionsLeftOff = new(BuiltInOccultOptionsLeftOff, StringComparer.Ordinal);

    private bool manualTargeting = true;

    private bool? rotationOn;

    private const int MaxEnableRetries = 10;

    private bool wantOn;

    private CombatActivity wantedActivity;

    private int enableRetries;

    private DateTime nextEnableRetryUtc;

    private uint? trackedPhantomJobId;

    public JobRotationBackendKind Kind => JobRotationBackendKind.Wrath;

    private static Lazy<Guid?> NewLease(IDalamudPluginInterface pluginInterface, OcelotPlugin plugin)
    {
        return new Lazy<Guid?>(
            () =>
            {
                WrathIPCWrapper.Init(pluginInterface, WrathIPCWrapper.ErrorType.All);
                // Wrath checks the first argument against loaded plugins (LeaseePluginDisabled),
                // so it must be the real InternalName, not the display name.
                return WrathIPCWrapper.RegisterForLease(pluginInterface.InternalName, plugin.Name);
            },
            LazyThreadSafetyMode.ExecutionAndPublication);
    }

    private Guid? Lease
    {
        get
        {
            lock (gate)
            {
                return lease.Value;
            }
        }
    }

    public void Prepare(JobRotationSessionOptions options)
    {
        manualTargeting = options.ManualTargeting;
        lock (gate)
        {
            occultOptionsLeftOff = BuildOccultOptionsLeftOff(options.DisabledOccultOptions);
        }

        if (!Lease.HasValue)
        {
            return;
        }

        // Wrath throws if settings are sent before this.
        SetAutoRotationState(false);
        rotationOn = false;
        EnsureCurrentJobReady();
        ApplyFarmingDefaults();
    }

    public void Enable(CombatActivity activity)
    {
        wantOn = true;
        wantedActivity = activity;

        // Wrath suspends the lease on a job change without telling us.
        if (rotationOn == true && farmingDefaultsApplied && Lease.HasValue)
        {
            if (DateTime.UtcNow < nextLeaseTouchUtc)
            {
                return;
            }

            nextLeaseTouchUtc = DateTime.UtcNow.AddSeconds(1);
            SetResult touch = WrathIPCWrapper.SetAutoRotationState(Lease.Value, true);
            if (touch != SetResult.InvalidLease)
            {
                return;
            }

            DropDeadLease();
        }

        if (!SetAutoRotationState(true))
        {
            return;
        }

        enableRetries = 0;
        rotationOn = true;
        EnsureCurrentJobReady();
        ApplyFarmingDefaults();
    }

    public void Disable()
    {
        wantOn = false;
        enableRetries = 0;
        if (rotationOn == false)
        {
            return;
        }

        _ = SetAutoRotationState(false);
        rotationOn = false;
    }

    // Don't set job-ready here: every tick it spams Wrath if the lease is lost.
    public void Refresh()
    {
        // A failed start (Wrath not ready yet) is retried a few times instead of never.
        if (!wantOn || rotationOn == true || enableRetries >= MaxEnableRetries || DateTime.UtcNow < nextEnableRetryUtc)
        {
            return;
        }

        enableRetries++;
        nextEnableRetryUtc = DateTime.UtcNow.AddSeconds(2);
        if (!Lease.HasValue)
        {
            DropDeadLease();
        }

        Enable(wantedActivity);
    }

    public void ClearAppliedCache() => rotationOn = null;

    public void SyncContentJob(uint? contentJobId)
    {
        if (!Lease.HasValue)
        {
            return;
        }

        lock (gate)
        {
            if (trackedPhantomJobId == contentJobId)
            {
                if (!occultSynced
                    && contentJobId is { } same
                    && occultRetries < MaxOccultRetries
                    && DateTime.UtcNow >= nextOccultRetryUtc)
                {
                    LockOccult(Lease.Value, same);
                }

                return;
            }

            uint? previous = trackedPhantomJobId;
            trackedPhantomJobId = contentJobId;
            occultRetries = 0;
            occultSynced = contentJobId is null;

            // Release the job you are leaving, or every phantom job stays enabled.
            if (previous is { } old && old != contentJobId)
            {
                TryReleaseOccult(Lease.Value, old);
            }

            if (contentJobId is { } next)
            {
                LockOccult(Lease.Value, next);
            }
        }
    }

    private void LockOccult(Guid leaseId, uint phantomJobId)
    {
        if (TryLockOccultOptimal(leaseId, phantomJobId))
        {
            occultSynced = true;
            return;
        }

        occultRetries++;
        nextOccultRetryUtc = DateTime.UtcNow.AddSeconds(5);
        if (!loggedOccultFailure)
        {
            loggedOccultFailure = true;
            logger.Warning("Wrath did not take the phantom job options for job {Job}; retrying every 5 s, up to {Max} times", phantomJobId, MaxOccultRetries);
        }
    }

    public void Teardown()
    {
        bool leaseCreated;
        lock (gate)
        {
            leaseCreated = lease.IsValueCreated;
        }

        // Without a lease there is nothing to switch off; reading it here would create one.
        if (!leaseCreated)
        {
            wantOn = false;
            rotationOn = null;
            return;
        }

        Disable();
        lock (gate)
        {
            trackedPhantomJobId = null;
        }

        ReleaseLease();
    }

    public void Dispose() => Teardown();

    private bool SetAutoRotationState(bool on)
    {
        return InvokeWithLeaseRecovery(id => WrathIPCWrapper.SetAutoRotationState(id, on));
    }

    private void ReleaseLease()
    {
        Lazy<Guid?> old;
        lock (gate)
        {
            old = lease;
            lease = NewLease(pluginInterface, plugin);
            farmingDefaultsApplied = false;
            rotationOn = null;
            trackedPhantomJobId = null;
        }

        if (old is { IsValueCreated: true, Value: { } id })
        {
            WrathIPCWrapper.ReleaseControl(id);
        }
    }

    private void DropDeadLease()
    {
        lock (gate)
        {
            lease = NewLease(pluginInterface, plugin);
            farmingDefaultsApplied = false;
            trackedPhantomJobId = null;
        }
    }

    private void EnsureCurrentJobReady()
    {
        _ = InvokeWithLeaseRecovery(WrathIPCWrapper.SetCurrentJobAutoRotationReady);
    }

    private void ApplyFarmingDefaults()
    {
        if (farmingDefaultsApplied)
        {
            return;
        }

        // With a new lease, Auto-Rotation must be on again before settings are sent.
        if (!InvokeWithLeaseRecovery(
                ApplyFarmingDefaultsTo,
                rearmAutoRotationAfterDrop: true))
        {
            return;
        }

        farmingDefaultsApplied = true;
    }

    private SetResult ApplyFarmingDefaultsTo(Guid id)
    {
        WrathIPCWrapper.SetAutoRotationConfigState(id, AutoRotationConfigOption.BypassFATE, true);
        WrathIPCWrapper.SetAutoRotationConfigState(
            id,
            AutoRotationConfigOption.DPSRotationMode,
            manualTargeting ? DPSRotationMode.Manual : DPSRotationMode.Nearest);
        WrathIPCWrapper.SetAutoRotationConfigState(
            id,
            AutoRotationConfigOption.UnTargetAndDisableForPenalty,
            true);
        return WrathIPCWrapper.SetAutoRotationConfigState(id, AutoRotationConfigOption.AutoCleanse, true);
    }

    private bool InvokeWithLeaseRecovery(
        Func<Guid, SetResult> action,
        bool rearmAutoRotationAfterDrop = false)
    {
        for (var attempt = 0; attempt < 2; attempt++)
        {
            if (!Lease.HasValue)
            {
                return false;
            }

            SetResult result = action(Lease.Value);
            if (result != SetResult.InvalidLease)
            {
                return IsAcceptable(result) || result == SetResult.IGNORED;
            }

            bool? desired = rotationOn;
            DropDeadLease();

            if (rearmAutoRotationAfterDrop && desired is { } on && Lease.HasValue)
            {
                SetResult restored = WrathIPCWrapper.SetAutoRotationState(Lease.Value, on);
                if (restored == SetResult.InvalidLease)
                {
                    continue;
                }
            }
        }

        return false;
    }

    private static HashSet<string> BuildOccultOptionsLeftOff(IReadOnlyCollection<string>? disabled)
    {
        HashSet<string> set = new(BuiltInOccultOptionsLeftOff, StringComparer.Ordinal);
        if (disabled != null)
        {
            set.UnionWith(disabled.Where(name => !string.IsNullOrWhiteSpace(name)));
        }

        return set;
    }

    private static bool IsOk(SetResult result) =>
        result is SetResult.Okay or SetResult.OkayWorking;

    private static bool IsAcceptable(SetResult result) =>
        result is SetResult.Okay or SetResult.OkayWorking or SetResult.Duplicate;

    private static void TryReleaseOccult(Guid leaseId, uint phantomJobId)
    {
        try
        {
            WrathIPCWrapper.SetOccultReadyForPhantomJob(leaseId, phantomJobId, enabled: false);
        }
        catch
        {
        }
    }

    private bool TryLockOccultOptimal(Guid leaseId, uint phantomJobId)
    {
        try
        {
            string? parent = WrathIPCWrapper.GetOccultParentComboName(phantomJobId);
            if (string.IsNullOrEmpty(parent))
            {
                return true;
            }

            List<string>? options = WrathIPCWrapper.GetOccultOptionNames(phantomJobId);

            bool bulk = IsOk(WrathIPCWrapper.SetOccultReadyForPhantomJob(leaseId, phantomJobId, enabled: true));

            if (!IsAcceptable(WrathIPCWrapper.SetComboState(leaseId, parent, comboState: true, autoState: true)))
            {
                return false;
            }

            if (options == null)
            {
                return true;
            }

            foreach (string option in options)
            {
                if (occultOptionsLeftOff.Contains(option))
                {
                    if (bulk)
                    {
                        WrathIPCWrapper.SetComboOptionState(leaseId, option, comboState: false);
                    }

                    continue;
                }

                if (!bulk)
                {
                    WrathIPCWrapper.SetComboOptionState(leaseId, option, comboState: true);
                }
            }

            return true;
        }
        catch
        {
            return false;
        }
    }
}
