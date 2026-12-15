using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using System.Threading.Tasks;
using System.Windows.Input;
using System.Windows.Media;
using TarnishedTool.Core;
using TarnishedTool.Enums;
using TarnishedTool.GameIds;
using TarnishedTool.Interfaces;
using TarnishedTool.Memory;
using TarnishedTool.Models;
using TarnishedTool.Utilities;
using TarnishedTool.Views.Windows;

namespace TarnishedTool.ViewModels;

public class EnemyViewModel : BaseViewModel
{
    private readonly IEnemyService _enemyService;
    private readonly HotkeyManager _hotkeyManager;
    private readonly IEmevdService _emevdService;
    private readonly IDlcService _dlcService;
    private readonly ISpEffectService _spEffectService;
    private readonly IParamService _paramService;
    private readonly IPlayerService _playerService;
    private readonly IEventService _eventService;
    private readonly IReminderService _reminderService;
    private readonly ITravelService _travelService;
    private readonly IChrInsService _chrInsService;

    public const uint LionMainBossEntityId = 20000800;
    public const int LionMainBossNpcParamId = 52100088;

    public const uint LionMinibossEntityId = 2046460800;
    public const int LionMinibossNpcParamId = 52100094;

    public const int LightningAnimationId = 20002;
    public const int DeathblightAnimationId = 20003;
    public const int FrostAnimationId = 20004;
    public const int WindAnimationId = 20006;

    public const int LightningPhaseSpEffectRowId = 20011210;
    public const int DeathblightPhaseSpEffectRowId = 20011218;
    public const int FrostPhaseSpEffectRowId = 20011211;
    public const int WindPhaseSpEffectRowId = 20011212;
    private const int SpEffectDurationOffset = 0x8;
    private const float SpEffectDuration = 120f;
    private const float LockedSpEffectDuration = -1f;
    public const int LionPhaseTransition = 20011216;
    private const float LionPhaseTransitionDuration = 30f;
    public const int LionTriplePhaseTransition = 20011237;
    private const float LionTripleTransitionDuration = 15f;
    private const int ChangeHpRateOffset = 0x9c;

    private const int MidraScreamFlagId = 28009212;

    private static readonly (uint RowId, float ChangeHpRate)[] MaleniaHpRecoveryRows =
    {
        (18401, -5f),
        (18402, -10f),
        (18403, -18f),
        (18405, -0.5f),
        (18410, -0.4f),
        (18411, -0.8f),
        (18412, -1.6f),
        (18413, -3.2f),
        (18414, -4.8f),
        (18415, -6.4f),
        (18416, -8.2f),
        (18417, -10.6f),
        (18418, -12.8f),
        (18419, -16.4f),
    };

    private static readonly uint[] MainBossPhaseSpEffectRowIds =
    {
        LightningPhaseSpEffectRowId,
        FrostPhaseSpEffectRowId,
        WindPhaseSpEffectRowId
    };

    private static readonly uint[] MiniBossPhaseSpEffectRowIds =
    {
        LightningPhaseSpEffectRowId,
        DeathblightPhaseSpEffectRowId,
        FrostPhaseSpEffectRowId,
        WindPhaseSpEffectRowId
    };

    private static readonly (uint RowId, float PercentageDamage)[] SerpentHunterPercentageDamageRows =
    {
        // Solo (No Coop)
        (19450, 1f), // 1%
        (19455, 2f), // 2%
        (19460, 4f), // 4%
        (19465, 11f), // 11%

        // 1 player coop
        (19451, 0.67f), // 0.67%
        (19456, 1.3f), // 1.3%
        (19461, 2.7f), // 2.7%
        (19466, 7.2f), // 7.2%

        // 2 players coop
        (19452, 0.5f), // 0.5%
        (19457, 1f), // 1%
        (19462, 2f), // 2%
        (19467, 5.5f), // 5.5%
    };


    private const string BossStatusDead = "Dead";
    private const string BossStatusAlive = "Alive";
    private const string BossStatusFirstEncounter = "Alive, First Encounter";

    private static readonly SolidColorBrush BossStatusDeadBrush =
        (SolidColorBrush)new BrushConverter().ConvertFrom("#e74c3c")!;

    private static readonly SolidColorBrush BossStatusAliveBrush =
        (SolidColorBrush)new BrushConverter().ConvertFrom("#2ecc71")!;

    private static readonly SolidColorBrush BossStatusDefaultBrush = Brushes.White;

    public const int NpcParamTableIndex = 6;
    public const int NpcParamSlotIndex = 0;
    public static readonly BitFlag InitializeDead = new(0x14D, 1 << 3);

    private bool _shouldSetNight;

    public const int PhaseTransitionCooldownSpEffectId = 20011216;

    private const int EbNpcThinkParamId = 22000000;
    private const int EldenStarsActIdx = 22;
    private DateTime _ebLastExecuted = DateTime.MinValue;
    private static readonly TimeSpan EbCooldownDuration = TimeSpan.FromSeconds(2);

    public SearchableGroupedCollection<string, BossRevive> BossRevives { get; }

    public EnemyViewModel(IEnemyService enemyService, IStateService stateService, HotkeyManager hotkeyManager,
        IEmevdService emevdService, IDlcService dlcService, ISpEffectService spEffectService,
        IParamService paramService, IPlayerService playerService, IEventService eventService,
        IReminderService reminderService, ITravelService travelService, IChrInsService chrInsService,
        IGameTickService gameTickService)
    {
        _enemyService = enemyService;
        _hotkeyManager = hotkeyManager;
        _emevdService = emevdService;
        _dlcService = dlcService;
        _spEffectService = spEffectService;
        _paramService = paramService;
        _playerService = playerService;
        _eventService = eventService;
        _reminderService = reminderService;
        _travelService = travelService;
        _chrInsService = chrInsService;

        stateService.Subscribe(State.Loaded, OnGameLoaded);
        stateService.Subscribe(State.NotLoaded, OnGameNotLoaded);
        stateService.Subscribe(State.FirstLoaded, OnGameFirstLoaded);

        gameTickService.Subscribe(BossStatusTick);

        EbForceActSequenceCommand = new DelegateCommand(ForceEbActSequence);
        SetLionMainBossLightningPhaseCommand = new DelegateCommand(ForceLionMainBossLightningPhase);
        SetLionMainBossFrostPhaseCommand = new DelegateCommand(ForceLionMainBossFrostPhase);
        SetLionMainBossWindPhaseCommand = new DelegateCommand(ForceLionMainBossWindPhase);
        SetLionMiniBossDeathblightPhaseCommand = new DelegateCommand(ForceLionMiniBossDeathblightPhase);
        SetLionMiniBossFrostPhaseCommand = new DelegateCommand(ForceLionMiniBossFrostPhase);
        SetLionMiniBossWindPhaseCommand = new DelegateCommand(ForceLionMiniBossWindPhase);
        SetLionMiniBossLightningPhaseCommand = new DelegateCommand(ForceLionMiniBossLightningPhase);

        ReviveBossCommand = new DelegateCommand(ReviveBoss);
        ReviveBossFirstEncounterCommand = new DelegateCommand(ReviveBossFirstEncounter);
        ReviveAllBossesCommand = new DelegateCommand(ReviveAllBosses);
        ReviveAllBossesAsFirstEncounterCommand = new DelegateCommand(ReviveAllBossesAsFirstEncounter);

        BossRevives = new SearchableGroupedCollection<string, BossRevive>(
            DataLoader.GetBossRevives(),
            (bossRevive, search) => bossRevive.BossName.ContainsFuzzy(search) ||
                                    bossRevive.Area.ContainsFuzzy(search),
            bossRevive => new[] { bossRevive.BossName, bossRevive.Area, bossRevive.IsDlc ? "DLC" : "Base Game" });

        SelectedAct = Acts.FirstOrDefault();

        RegisterHotkeys();
    }

    #region Commands

    public ICommand EbForceActSequenceCommand { get; set; }
    public ICommand SetLionMainBossLightningPhaseCommand { get; set; }
    public ICommand SetLionMainBossFrostPhaseCommand { get; set; }
    public ICommand SetLionMainBossWindPhaseCommand { get; set; }
    public ICommand SetLionMiniBossDeathblightPhaseCommand { get; set; }
    public ICommand SetLionMiniBossFrostPhaseCommand { get; set; }
    public ICommand SetLionMiniBossWindPhaseCommand { get; set; }
    public ICommand SetLionMiniBossLightningPhaseCommand { get; set; }

    public ICommand ReviveBossCommand { get; set; }
    public ICommand ReviveBossFirstEncounterCommand { get; set; }
    public ICommand ReviveAllBossesCommand { get; set; }
    public ICommand ReviveAllBossesAsFirstEncounterCommand { get; set; }

    #endregion

    #region Properties

    private bool _areOptionsEnabled;

    public bool AreOptionsEnabled
    {
        get => _areOptionsEnabled;
        set => SetProperty(ref _areOptionsEnabled, value);
    }

    private bool _isDlcAvailable;

    public bool IsDlcAvailable
    {
        get => _isDlcAvailable;
        set => SetProperty(ref _isDlcAvailable, value);
    }

    private bool _isNoDeathEnabled;

    public bool IsNoDeathEnabled
    {
        get => _isNoDeathEnabled;
        set
        {
            SetProperty(ref _isNoDeathEnabled, value);
            _enemyService.ToggleNoDeath(_isNoDeathEnabled);
        }
    }

    private bool _isNoDamageEnabled;

    public bool IsNoDamageEnabled
    {
        get => _isNoDamageEnabled;
        set
        {
            if (SetProperty(ref _isNoDamageEnabled, value))
            {
                _enemyService.ToggleNoDamage(_isNoDamageEnabled);
                RemoveSerpentHunterPercentageDamage(_isNoDamageEnabled);
            }
        }
    }

    private bool _isNoHitEnabled;

    public bool IsNoHitEnabled
    {
        get => _isNoHitEnabled;
        set
        {
            SetProperty(ref _isNoHitEnabled, value);
            _enemyService.ToggleNoHit(_isNoHitEnabled);
        }
    }

    private bool _isNoAttackEnabled;

    public bool IsNoAttackEnabled
    {
        get => _isNoAttackEnabled;
        set
        {
            SetProperty(ref _isNoAttackEnabled, value);
            _enemyService.ToggleNoAttack(_isNoAttackEnabled);
        }
    }

    private bool _isNoMoveEnabled;

    public bool IsNoMoveEnabled
    {
        get => _isNoMoveEnabled;
        set
        {
            SetProperty(ref _isNoMoveEnabled, value);
            _enemyService.ToggleNoMove(_isNoMoveEnabled);
        }
    }

    private bool _isDisableAiEnabled;

    public bool IsDisableAiEnabled
    {
        get => _isDisableAiEnabled;
        set
        {
            SetProperty(ref _isDisableAiEnabled, value);
            _enemyService.ToggleDisableAi(_isDisableAiEnabled);
        }
    }

    private bool _isTargetingViewEnabled;

    public bool IsTargetingViewEnabled
    {
        get => _isTargetingViewEnabled;
        set
        {
            if (!SetProperty(ref _isTargetingViewEnabled, value)) return;
            _enemyService.ToggleTargetingView(_isTargetingViewEnabled);
            if (!_isTargetingViewEnabled)
            {
                IsDrawReducedTargetViewEnabled = false;
            }
        }
    }

    private bool _isDrawReducedTargetViewEnabled;

    public bool IsDrawReducedTargetViewEnabled
    {
        get => _isDrawReducedTargetViewEnabled;
        set
        {
            if (!SetProperty(ref _isDrawReducedTargetViewEnabled, value)) return;
            _enemyService.ToggleReducedTargetingView(_isDrawReducedTargetViewEnabled);
            _enemyService.SetTargetViewMaxDist(ReducedTargetViewDistance);
        }
    }

    private float _reducedTargetViewDistance = 100;

    public float ReducedTargetViewDistance
    {
        get => _reducedTargetViewDistance;
        set
        {
            if (!SetProperty(ref _reducedTargetViewDistance, value)) return;
            if (!IsDrawReducedTargetViewEnabled) return;
            _enemyService.SetTargetViewMaxDist(_reducedTargetViewDistance);
        }
    }

    private bool _isDrawNavigationRouteEnabled;

    public bool IsDrawNavigationRouteEnabled
    {
        get => _isDrawNavigationRouteEnabled;
        set
        {
            SetProperty(ref _isDrawNavigationRouteEnabled, value);
            _enemyService.ToggleDrawNavigationRoute(_isDrawNavigationRouteEnabled);
        }
    }

    private bool _isRykardNoMegaEnabled;

    public bool IsRykardNoMegaEnabled
    {
        get => _isRykardNoMegaEnabled;
        set
        {
            SetProperty(ref _isRykardNoMegaEnabled, value);
            _enemyService.ToggleRykardMega(_isRykardNoMegaEnabled);
        }
    }

    private bool _isMaleniaNoHpRecoveryEnabled;

    public bool IsMaleniaNoHpRecoveryEnabled
    {
        get => _isMaleniaNoHpRecoveryEnabled;
        set
        {
            if (!SetProperty(ref _isMaleniaNoHpRecoveryEnabled, value)) return;
            SetMaleniaNoHpRecovery(_isMaleniaNoHpRecoveryEnabled);
        }
    }

    private void SetLionPhaseSpEffectsLockState(uint entityId, bool locked, uint[] spEffectRowIds)
    {
        var chrIns = _chrInsService.ChrInsByEntityId(entityId);
        if (chrIns == 0) return;

        var (tableIndex, slotIndex) = ParamIndices.All["SpEffectParam"];
        float duration = locked ? LockedSpEffectDuration : SpEffectDuration;

        foreach (var rowId in spEffectRowIds)
        {
            var row = _paramService.GetParamRow(tableIndex, slotIndex, rowId);
            if (row == 0) continue;

            _paramService.Write(row, SpEffectDurationOffset, duration);

            if (_spEffectService.HasSpEffect(chrIns, rowId))
                _spEffectService.ApplySpEffect(chrIns, rowId);
        }
    }

    // Reverting phase transition durations to normal on unlock because it didn't do that before
    private void SetLionTransitionSpEffectsLockState(uint entityId, bool locked)
    {
        if (locked) return;

        var chrIns = _chrInsService.ChrInsByEntityId(entityId);
        if (chrIns == 0) return;

        var (tableIndex, slotIndex) = ParamIndices.All["SpEffectParam"];

        SetTransitionSpEffectDuration(chrIns, tableIndex, slotIndex, LionPhaseTransition, LionPhaseTransitionDuration);
        SetTransitionSpEffectDuration(chrIns, tableIndex, slotIndex, LionTriplePhaseTransition,
            LionTripleTransitionDuration);
    }

    private void SetTransitionSpEffectDuration(nint chrIns, int tableIndex, int slotIndex, uint rowId, float duration)
    {
        var row = _paramService.GetParamRow(tableIndex, slotIndex, rowId);
        if (row == 0) return;

        _paramService.Write(row, SpEffectDurationOffset, duration);

        _spEffectService.ApplySpEffect(chrIns, rowId);
    }

    private bool _isLionMainBossPhaseLockEnabled;

    public bool IsLionMainBossPhaseLockEnabled
    {
        get => _isLionMainBossPhaseLockEnabled;
        set
        {
            SetProperty(ref _isLionMainBossPhaseLockEnabled, value);
            if (_isLionMainBossPhaseLockEnabled) IsLionMiniBossPhaseLockEnabled = false;
            _enemyService.ToggleLionCooldownHook(_isLionMainBossPhaseLockEnabled, LionMainBossNpcParamId);
            if (_isLionMainBossPhaseLockEnabled) ApplyLionSpEffects(LionMainBossEntityId);
            else RemoveLionSpEffects(LionMainBossEntityId);
            SetLionPhaseSpEffectsLockState(LionMainBossEntityId, _isLionMainBossPhaseLockEnabled,
                MainBossPhaseSpEffectRowIds);
            SetLionTransitionSpEffectsLockState(LionMainBossEntityId, _isLionMainBossPhaseLockEnabled);
        }
    }

    private bool _isLionMiniBossPhaseLockEnabled;

    public bool IsLionMiniBossPhaseLockEnabled
    {
        get => _isLionMiniBossPhaseLockEnabled;
        set
        {
            SetProperty(ref _isLionMiniBossPhaseLockEnabled, value);
            if (_isLionMiniBossPhaseLockEnabled) IsLionMainBossPhaseLockEnabled = false;
            _enemyService.ToggleLionCooldownHook(_isLionMiniBossPhaseLockEnabled, LionMinibossNpcParamId);
            if (_isLionMiniBossPhaseLockEnabled) ApplyLionSpEffects(LionMinibossEntityId);
            else RemoveLionSpEffects(LionMinibossEntityId);
            SetLionPhaseSpEffectsLockState(LionMinibossEntityId, _isLionMiniBossPhaseLockEnabled,
                MiniBossPhaseSpEffectRowIds);
            SetLionTransitionSpEffectsLockState(LionMinibossEntityId, _isLionMiniBossPhaseLockEnabled);
        }
    }

    public IReadOnlyList<Act> Acts { get; } = DataLoader.GetEbActs().ToList();

    private Act _selectedAct;

    public Act SelectedAct
    {
        get => _selectedAct;
        set => SetProperty(ref _selectedAct, value);
    }

    private string _selectedBossStatus;

    public string SelectedBossStatus
    {
        get => _selectedBossStatus;
        set => SetProperty(ref _selectedBossStatus, value);
    }

    private SolidColorBrush _selectedBossStatusColor = BossStatusDefaultBrush;

    public SolidColorBrush SelectedBossStatusColor
    {
        get => _selectedBossStatusColor;
        set => SetProperty(ref _selectedBossStatusColor, value);
    }

    #endregion

    #region Private Methods

    private void OnGameLoaded()
    {
        AreOptionsEnabled = true;
        IsDlcAvailable = _dlcService.IsDlcAvailable;
        if (_shouldSetNight)
        {
            _shouldSetNight = false;
            _emevdService.ExecuteEmevdCommand(Emevd.EmevdCommands.SetNight);
        }
    }

    private void OnGameNotLoaded()
    {
        AreOptionsEnabled = false;
        SelectedBossStatus = string.Empty;
        SelectedBossStatusColor = BossStatusDefaultBrush;
        IsLionMainBossPhaseLockEnabled = false;
        IsLionMiniBossPhaseLockEnabled = false;
    }

    private void BossStatusTick()
    {
        SelectedBossStatus = GetBossStatus(BossRevives.SelectedItem);
        SelectedBossStatusColor = GetBossStatusColor(SelectedBossStatus);
    }

    private void OnGameFirstLoaded()
    {
        if (IsNoDeathEnabled) _enemyService.ToggleNoDeath(true);
        if (IsNoDamageEnabled)
        {
            _enemyService.ToggleNoDamage(true);
            RemoveSerpentHunterPercentageDamage(true);
        }

        if (IsNoHitEnabled) _enemyService.ToggleNoHit(true);
        if (IsNoAttackEnabled) _enemyService.ToggleNoAttack(true);
        if (IsNoMoveEnabled) _enemyService.ToggleNoMove(true);
        if (IsDisableAiEnabled) _enemyService.ToggleDisableAi(true);
        if (IsRykardNoMegaEnabled) _enemyService.ToggleRykardMega(true);
        if (IsMaleniaNoHpRecoveryEnabled) SetMaleniaNoHpRecovery(true);
        if (IsTargetingViewEnabled) _enemyService.ToggleTargetingView(true);
        if (IsDrawReducedTargetViewEnabled && IsTargetingViewEnabled)
            _enemyService.ToggleReducedTargetingView(true);
        if (IsDrawReducedTargetViewEnabled && IsTargetingViewEnabled)
            _enemyService.SetTargetViewMaxDist(ReducedTargetViewDistance);
    }

    private void RegisterHotkeys()
    {
        _hotkeyManager.RegisterAction(HotkeyActions.AllNoDeath, () => { IsNoDeathEnabled = !IsNoDeathEnabled; });
        _hotkeyManager.RegisterAction(HotkeyActions.AllNoDamage, () => { IsNoDamageEnabled = !IsNoDamageEnabled; });
        _hotkeyManager.RegisterAction(HotkeyActions.AllNoHit, () => { IsNoHitEnabled = !IsNoHitEnabled; });
        _hotkeyManager.RegisterAction(HotkeyActions.AllNoAttack, () => { IsNoAttackEnabled = !IsNoAttackEnabled; });
        _hotkeyManager.RegisterAction(HotkeyActions.AllNoMove, () => { IsNoMoveEnabled = !IsNoMoveEnabled; });
        _hotkeyManager.RegisterAction(HotkeyActions.AllDisableAi, () => { IsDisableAiEnabled = !IsDisableAiEnabled; });
        _hotkeyManager.RegisterAction(HotkeyActions.AllTargetingView,
            () => { IsTargetingViewEnabled = !IsTargetingViewEnabled; });
        _hotkeyManager.RegisterAction(HotkeyActions.ForceEbActSequence, () => SafeExecute(ForceEbActSequence));
        _hotkeyManager.RegisterAction(HotkeyActions.ReviveSelectedBoss, () => SafeExecute(ReviveBoss));
        _hotkeyManager.RegisterAction(HotkeyActions.ReviveSelectedBossFirstEncounter,
            () => SafeExecute(ReviveBossFirstEncounter));
        _hotkeyManager.RegisterAction(HotkeyActions.ReviveAllBosses, () => SafeExecute(ReviveAllBosses));
        _hotkeyManager.RegisterAction(HotkeyActions.ReviveAllBossesFirstEncounter,
            () => SafeExecute(ReviveAllBossesAsFirstEncounter));
        _hotkeyManager.RegisterAction(HotkeyActions.RestOnRevive,
            () => { IsRestOnReviveEnabled = IsRestOnReviveEnabled; });
        _hotkeyManager.RegisterAction(HotkeyActions.DrawNavigationRoute,
            () => { IsDrawNavigationRouteEnabled = !IsDrawNavigationRouteEnabled; });
        _hotkeyManager.RegisterAction(HotkeyActions.RykardNoMega,
            () => { IsRykardNoMegaEnabled = !IsRykardNoMegaEnabled; });
        _hotkeyManager.RegisterAction(HotkeyActions.MaleniaNoHpRecovery,
            () => { IsMaleniaNoHpRecoveryEnabled = !IsMaleniaNoHpRecoveryEnabled; });
        _hotkeyManager.RegisterAction(HotkeyActions.LionMainLightning,
            () => SafeExecute(ForceLionMainBossLightningPhase));
        _hotkeyManager.RegisterAction(HotkeyActions.LionMainFrost, () => SafeExecute(ForceLionMainBossFrostPhase));
        _hotkeyManager.RegisterAction(HotkeyActions.LionMainWind, () => SafeExecute(ForceLionMainBossWindPhase));
        _hotkeyManager.RegisterAction(HotkeyActions.LionMainLockPhase,
            () => { IsLionMainBossPhaseLockEnabled = !IsLionMainBossPhaseLockEnabled; });
        _hotkeyManager.RegisterAction(HotkeyActions.LionMiniDeathblight,
            () => SafeExecute(ForceLionMiniBossDeathblightPhase));
        _hotkeyManager.RegisterAction(HotkeyActions.LionMiniLightning,
            () => SafeExecute(ForceLionMiniBossLightningPhase));
        _hotkeyManager.RegisterAction(HotkeyActions.LionMiniFrost, () => SafeExecute(ForceLionMiniBossFrostPhase));
        _hotkeyManager.RegisterAction(HotkeyActions.LionMiniWind, () => SafeExecute(ForceLionMiniBossWindPhase));
        _hotkeyManager.RegisterAction(HotkeyActions.LionMiniLockPhase,
            () => { IsLionMiniBossPhaseLockEnabled = !IsLionMiniBossPhaseLockEnabled; });
    }

    private void SafeExecute(Action action)
    {
        if (!AreOptionsEnabled) return;
        action();
    }

    private void ForceEbActSequence()
    {
        var now = DateTime.UtcNow;
        if (now - _ebLastExecuted < EbCooldownDuration) return;
        _ebLastExecuted = now;
        int[] acts = [EldenStarsActIdx, SelectedAct.ActIdx];
        _enemyService.ForceActSequence(acts, EbNpcThinkParamId);
    }

    private void RemoveSerpentHunterPercentageDamage(bool enabled)
    {
        var (tableIndex, slotIndex) = ParamIndices.All["SpEffectParam"];

        foreach (var (rowId, percentageDamage) in SerpentHunterPercentageDamageRows)
        {
            nint row = _paramService.GetParamRow(tableIndex, slotIndex, rowId);
            if (row == 0) return;

            float changeHpRate = enabled ? 0f : percentageDamage;
            _paramService.Write(row, ChangeHpRateOffset, changeHpRate);
        }
    }

    private void SetMaleniaNoHpRecovery(bool enabled)
    {
        var (tableIndex, slotIndex) = ParamIndices.All["SpEffectParam"];

        foreach (var (rowId, vanillaChangeHpRate) in MaleniaHpRecoveryRows)
        {
            nint row = _paramService.GetParamRow(tableIndex, slotIndex, rowId);
            if (row == 0) return;

            _paramService.Write(row, ChangeHpRateOffset, enabled ? 0f : vanillaChangeHpRate);
        }
    }

    private void ApplyLionSpEffects(uint entityId)
    {
        var chrIns = _chrInsService.ChrInsByEntityId(entityId);
        if (chrIns == 0) return;
        _spEffectService.ApplySpEffect(chrIns, PhaseTransitionCooldownSpEffectId);
        _spEffectService.ApplySpEffect(chrIns,
            LionTriplePhaseTransition); //Some 15sec duration speffect, needed for no triple phase attack in lightning phase
        _spEffectService.ApplySpEffect(chrIns, 20011245); // Phase 2 active
    }

    private void RemoveLionSpEffects(uint entityId)
    {
        var chrIns = _chrInsService.ChrInsByEntityId(entityId);
        if (chrIns == 0) return;
        _spEffectService.RemoveSpEffect(chrIns, PhaseTransitionCooldownSpEffectId);
        _spEffectService.RemoveSpEffect(chrIns, LionTriplePhaseTransition);
    }

    private void ForceLionMainBossLightningPhase()
    {
        _reminderService.TrySetReminder();
        _emevdService.ExecuteEmevdCommand(
            Emevd.EmevdCommands.ForceAnimationPlayback(LionMainBossEntityId, LightningAnimationId));
    }

    private void ForceLionMainBossFrostPhase()
    {
        _reminderService.TrySetReminder();
        _emevdService.ExecuteEmevdCommand(
            Emevd.EmevdCommands.ForceAnimationPlayback(LionMainBossEntityId, FrostAnimationId));
    }

    private void ForceLionMainBossWindPhase()
    {
        _reminderService.TrySetReminder();
        _emevdService.ExecuteEmevdCommand(
            Emevd.EmevdCommands.ForceAnimationPlayback(LionMainBossEntityId, WindAnimationId));
    }

    private void ForceLionMiniBossDeathblightPhase()
    {
        _reminderService.TrySetReminder();
        _emevdService.ExecuteEmevdCommand(
            Emevd.EmevdCommands.ForceAnimationPlayback(LionMinibossEntityId, DeathblightAnimationId));
    }

    private void ForceLionMiniBossFrostPhase()
    {
        _reminderService.TrySetReminder();
        _emevdService.ExecuteEmevdCommand(
            Emevd.EmevdCommands.ForceAnimationPlayback(LionMinibossEntityId, FrostAnimationId));
    }

    private void ForceLionMiniBossWindPhase()
    {
        _reminderService.TrySetReminder();
        _emevdService.ExecuteEmevdCommand(
            Emevd.EmevdCommands.ForceAnimationPlayback(LionMinibossEntityId, WindAnimationId));
    }

    private void ForceLionMiniBossLightningPhase()
    {
        _reminderService.TrySetReminder();
        _emevdService.ExecuteEmevdCommand(
            Emevd.EmevdCommands.ForceAnimationPlayback(LionMinibossEntityId, LightningAnimationId));
    }

    private void ReviveBoss()
    {
        var bossRevive = BossRevives.SelectedItem;

        if (!AreOptionsEnabled) return;
        if (!CheckDtsValidity(bossRevive)) return;
        if (!CheckRominaValidity(bossRevive)) return;

        SetBossFlags(bossRevive, isFirstEncounter: false);
        var playerBlockId = _playerService.GetBlockId();
        if (playerBlockId != bossRevive.BlockId &&
            (bossRevive.BossBlockIds == null || !bossRevive.BossBlockIds.Contains(playerBlockId)))
            return;

        if (bossRevive.ShouldSetNight) _shouldSetNight = true;

        _ = Task.Run(() =>
        {
            _travelService.WarpToBlockId(bossRevive.Position);
            if (IsRestOnReviveEnabled)
            {
                _emevdService.ExecuteEmevdCommand(Emevd.EmevdCommands.Rest);
                _playerService.RefreshFromStorage();
            }
        });
    }

    private void ReviveBossFirstEncounter()
    {
        var bossRevive = BossRevives.SelectedItem;

        if (!AreOptionsEnabled) return;
        if (!CheckDtsValidity(bossRevive)) return;
        if (!CheckRominaValidity(bossRevive)) return;

        SetBossFlags(bossRevive, isFirstEncounter: true);
        var playerBlockId = _playerService.GetBlockId();
        if (playerBlockId != bossRevive.BlockId &&
            (bossRevive.BossBlockIds == null || !bossRevive.BossBlockIds.Contains(playerBlockId)))
            return;

        if (bossRevive.ShouldSetNight) _shouldSetNight = true;

        _ = Task.Run(() =>
        {
            _travelService.WarpToBlockId(bossRevive.PositionFirstEncounter);
            if (IsRestOnReviveEnabled)
            {
                _emevdService.ExecuteEmevdCommand(Emevd.EmevdCommands.Rest);
                _playerService.RefreshFromStorage();
            }
        });
    }

    private void ReviveAllBosses()
    {
        HandleReviveAllWarp(useFirstEncounter: false);
    }

    private void ReviveAllBossesAsFirstEncounter()
    {
        HandleReviveAllWarp(useFirstEncounter: true);
    }

    // Calculate what boss is closest to warp to
    private float CalculateDistance(Vector3 pos1, Vector3 pos2)
    {
        return Vector3.Distance(pos1, pos2);
    }

    private void HandleReviveAllWarp(bool useFirstEncounter)
    {
        if (!AreOptionsEnabled) return;
        // Find nearest bosses to warp to
        var playerBlockId = _playerService.GetBlockId();
        var bossesInBlock = new List<BossRevive>();

        // check dts and romina disable flags
        var skipDts = IsAshenCapitalActive();
        var skipRomina = AreThornsBurnt();

        foreach (var bossRevive in BossRevives.AllItems)
        {
            // Skip to avoid ruining game progression
            if (skipDts && BossNameContains(bossRevive, Dts)) continue;
            if (skipRomina && BossNameContains(bossRevive, Romina)) continue;
        
            SetBossFlags(bossRevive, useFirstEncounter);
            if (bossRevive.BlockId == playerBlockId ||
                (bossRevive.BossBlockIds != null && bossRevive.BossBlockIds.Contains(playerBlockId)))
            {
                bossesInBlock.Add(bossRevive);
            }
        }

        if (!bossesInBlock.Any())
        {
            _emevdService.ExecuteEmevdCommand(Emevd.EmevdCommands.ReloadArea);
            if (IsRestOnReviveEnabled)
            {
                _emevdService.ExecuteEmevdCommand(Emevd.EmevdCommands.Rest);
                _playerService.RefreshFromStorage();
            }

            return;
        }

        // Check Map Coords to decide who is the closest boss
        var mapLocation = _playerService.GetMapLocation();
        var playerMapPos = mapLocation.MapCoords;
        var bossDistances = bossesInBlock
            .Select(b => new
            {
                Boss = b,
                Distance = CalculateDistance(playerMapPos,
                    useFirstEncounter ? b.PositionFirstEncounter.Coords : b.Position.Coords)
            })
            .OrderBy(bd => bd.Distance)
            .ToList();

        var closestBoss = bossDistances.First();
        BossRevive selectedBoss;
        // Create a list if multiple bosses are within similar distance to the player (10 units)
        var nearbyBosses = bossDistances
            .Where(bd => Math.Abs(bd.Distance - closestBoss.Distance) <= 10)
            .ToList();

        if (nearbyBosses.Count > 1)
        {
            selectedBoss = ShowBossSelectionDialog(nearbyBosses.Select(bd => bd.Boss).ToList());
            if (selectedBoss == null)
            {
                // If user cancels
                _emevdService.ExecuteEmevdCommand(Emevd.EmevdCommands.ReloadArea);
                if (IsRestOnReviveEnabled)
                {
                    _emevdService.ExecuteEmevdCommand(Emevd.EmevdCommands.Rest);
                    _playerService.RefreshFromStorage();
                }

                return;
            }
        }
        else
        {
            // Message Box to warn the player
            var result = MsgBox.ShowYesNo(
                "Player is inside or close to a boss room. Would you like to warp?",
                "Warp Confirmation");
            if (!result)
            {
                _emevdService.ExecuteEmevdCommand(Emevd.EmevdCommands.ReloadArea);
                if (IsRestOnReviveEnabled)
                {
                    _emevdService.ExecuteEmevdCommand(Emevd.EmevdCommands.Rest);
                    _playerService.RefreshFromStorage();
                }

                return;
            }

            selectedBoss = closestBoss.Boss;
        }

        // Switch to night if closest boss needs it
        if (selectedBoss.ShouldSetNight)
            _shouldSetNight = true;

        var targetPosition = useFirstEncounter
            ? selectedBoss.PositionFirstEncounter
            : selectedBoss.Position;
        _ = Task.Run(() =>
        {
            _travelService.WarpToBlockId(targetPosition);
            if (IsRestOnReviveEnabled)
            {
                _emevdService.ExecuteEmevdCommand(Emevd.EmevdCommands.Rest);
                _playerService.RefreshFromStorage();
            }
        });
    }


    private static bool BossNameContains(BossRevive bossRevive, string name) =>
        bossRevive.BossName != null &&
        bossRevive.BossName.IndexOf(name, StringComparison.OrdinalIgnoreCase) >= 0;

    private const string Dts = "Draconic Tree Sentinel";
    private const string Romina = "Romina Saint of the Bud";

    private bool IsAshenCapitalActive() => _eventService.AreAllEventsTrue([300, 301]); // Erdtree is burning
    private bool AreThornsBurnt() => _eventService.AreAllEventsTrue([330, 20010196]);

    // Check if player is in Ashen Capital
    private bool CheckDtsValidity(BossRevive bossRevive)
    {
        if (!BossNameContains(bossRevive, Dts) || !IsAshenCapitalActive()) return true;

        return MsgBox.ShowYesNo(
            "Draconic Tree Sentinel can only be fought in the disabled Royal Capital and it appears that the player has moved to Leyndell, Ashen Capital...\n\n" +
            "Reviving him will restore it but you will lose access to the post destined death Capital Rampart and will likely die if you go down the lift from East Rampart when in the Ashen Capital.\n\n" +
            "Revive Draconic Tree Sentinel anyway?\n\n" +
            "Note:\nThis change can be reverted at any point by re-enabling Flags 300 and 301 in the Event Tab",
            "Boss Revive Warning");
    }

    private bool CheckRominaValidity(BossRevive bossRevive)
    {
        if (!BossNameContains(bossRevive, Romina) || !AreThornsBurnt()) return true;

        return MsgBox.ShowYesNo(
            "Romina, Saint of the Bud can only be fought in the pre-burnt sealing tree map of Rauh and it appears that the player has already gained access to Enir-Ilim.\n\n" +
            "Reviving her will restore it but you will notice visual bugs and lose access to the staircase/lift section after Divine Beast Dancing Lion that's connected to Enir-Ilim.\n\n" +
            "Revive Romina, Saint of the Bud anyway?\n\n" +
            "Note:\nThis change can be reverted at any point by re-enabling Flags 330 and 20010196 in the Event Tab",
            "Boss Revive Warning");
    }

    private BossRevive ShowBossSelectionDialog(List<BossRevive> bosses)
    {
        var dialog = new BossSelectionWindow(bosses);
        return dialog.ShowDialog() == true ? dialog.SelectedBoss : null;
    }

    private bool _isRestOnReviveEnabled;

    public bool IsRestOnReviveEnabled
    {
        get => _isRestOnReviveEnabled;
        set => SetProperty(ref _isRestOnReviveEnabled, value);
    }

    private void SetBossFlags(BossRevive bossRevive, bool isFirstEncounter)
    {
        if (bossRevive.IsDlc && !IsDlcAvailable) return;
        if (!bossRevive.IsInitializeDeadSet) SetInitializeDead(bossRevive.NpcParamIds);

        if (isFirstEncounter)
        {
            foreach (var flag in bossRevive.FirstEncounterFlags)
                _eventService.SetEvent(flag.EventId, flag.SetValue);
        }

        foreach (var flag in bossRevive.BossFlags)
            _eventService.SetEvent(flag.EventId, flag.SetValue);
    }

    private string GetBossStatus(BossRevive bossRevive)
    {
        if (bossRevive?.BossFlags == null || bossRevive.BossFlags.Count == 0)
            return string.Empty;

        var firstBossFlagDead = _eventService.ReadEvent(bossRevive.BossFlags[0].EventId);

        if (firstBossFlagDead)
            return BossStatusDead;

        bool hasFirstEncounterFlags = bossRevive.FirstEncounterFlags != null &&
                                      bossRevive.FirstEncounterFlags.Count > 0;

        if (hasFirstEncounterFlags)
        {
            var allFirstEncounterFlagsTrue = bossRevive.FirstEncounterFlags
                .Where(f => f.EventId != MidraScreamFlagId)
                .All(f => _eventService.ReadEvent(f.EventId));

            return allFirstEncounterFlagsTrue ? BossStatusAlive : BossStatusFirstEncounter;
        }

        return BossStatusAlive;
    }

    private SolidColorBrush GetBossStatusColor(string status) => status switch
    {
        BossStatusDead => BossStatusDeadBrush,
        BossStatusAlive => BossStatusAliveBrush,
        BossStatusFirstEncounter => BossStatusAliveBrush,
        _ => BossStatusDefaultBrush
    };

    private void SetInitializeDead(List<uint> npcParamIds)
    {
        foreach (var npcParamId in npcParamIds)
        {
            var paramRow = _paramService.GetParamRow(NpcParamTableIndex, NpcParamSlotIndex, npcParamId);
            _paramService.SetBit(paramRow, InitializeDead.Offset, InitializeDead.Bit, true);
        }
    }

    #endregion
}