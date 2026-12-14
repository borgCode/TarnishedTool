using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Input;
using TarnishedTool.Core;
using TarnishedTool.Enums;
using TarnishedTool.GameIds;
using TarnishedTool.Interfaces;
using TarnishedTool.Models;
using TarnishedTool.Utilities;
using TarnishedTool.Views.Windows;

namespace TarnishedTool.ViewModels
{
    public class UtilityViewModel : BaseViewModel
    {
        private const float DefaultNoclipMultiplier = 1f;

        private float _desiredGameSpeed = -1f;
        private const float DefaultGameSpeed = 1f;
        private const float Epsilon = 0.0001f;

        private bool _wasNoDeathEnabled;
        private bool _wasTorrentNoDeathEnabled;

        private ShopSelectorWindow _shopSelectorWindow;

        private readonly IUtilityService _utilityService;
        private readonly IEzStateService _ezStateService;
        private readonly IPlayerService _playerService;
        private readonly HotkeyManager _hotkeyManager;
        private readonly PlayerViewModel _playerViewModel;
        private readonly IDlcService _dlcService;
        private readonly ISpEffectService _spEffectService;
        private readonly IFlaskService _flaskService;
        private readonly IParamService _paramService;
        private readonly IEmevdService _emevdService;

        public const int MaterialId01Offset = 0x0;

        /* saving those just in case I decide to add no crafting cost
        public const int MaterialId02Offset = 0x4;
        public const int MaterialId03Offset = 0x8;
        public const int MaterialId04Offset = 0xc;
        public const int MaterialId05Offset = 0x10;
        public const int MaterialId06Offset = 0x14;
        */

        public const int ItemNum01Offset = 0x20;
        private List<byte[]>? _originalMaterialIds;
        private List<byte[]>? _originalItemNums;

        public const int ReinforcePriceRateOffset = 0x68;
        public const int BaseChangePriceRateOffset = 0x6C;
        private List<byte[]>? _originalReinforcePriceRate;
        private List<byte[]>? _originalBaseChangePriceRate;

        // All Discardable
        public const int EquipParamAccessoryDiscardOffset = 0x40;
        public const int EquipParamGemDiscardOffset = 0x34;
        public const int EquipParamGoodsDiscardOffset = 0x49;
        public const int EquipParamProtectorDiscardOffset = 0xe3;
        public const int EquipParamWeaponDiscardOffset = 0x109;

        private List<byte[]>? _originalAccessoryDiscard;
        private List<byte[]>? _originalGemDiscard;
        private List<byte[]>? _originalGoodsDiscard;
        private List<byte[]>? _originalProtectorDiscard;
        private List<byte[]>? _originalWeaponDiscard;

        // Break Objects Stuff

        public const int AtkParamPcAtkObjOffset = 0x62;
        public const int AtkParamPcAtkObjVal = 0;
        public const int AtkParamPcAtkBehaviourOffset = 0x82;
        public const int AtkParamPcAtkBehaviourVal = 7;

        public const int AtkParamPcAppearAiSoundOffset = 0x90;
        public const int AtkParamPcAppearAiSoundVal = 2030;

        public const int AtkParamPcHitAiSoundOffset = 0x94;
        public const int AtkParamPcHitAiSoundVal = 2130;

        public const int ShackleRowId = 10214000;

        public const int ModifiedBehaviourRowId = 600000800;
        public const int OriginalRowId = 200002340;
        public const int ReferenceIdOffset = 0xc;


        private static readonly uint[] DisableGraceWarpIds = [4270, 4271, 4272, 4282, 4286, 4288];
        private readonly List<EquipMtrlUpgrades> _equipMtrlUpgrades = DataLoader.GetEquipMtrlUpgrades();
        private readonly Dictionary<uint, (int Material, int ItemNum)> _originalEquipMtrlUpgradeMaterials = new();

        private readonly List<ShopCommand> _allShops;

        public UtilityViewModel(IUtilityService utilityService, IStateService stateService,
            IEzStateService ezStateService, IPlayerService playerService, HotkeyManager hotkeyManager,
            PlayerViewModel playerViewModel, IDlcService dlcService,
            ISpEffectService spEffectService, IFlaskService flaskService, IParamService paramService,
            IEmevdService emevdService)
        {
            _utilityService = utilityService;
            _ezStateService = ezStateService;
            _playerService = playerService;
            _hotkeyManager = hotkeyManager;
            _playerViewModel = playerViewModel;
            _dlcService = dlcService;
            _spEffectService = spEffectService;
            _flaskService = flaskService;
            _paramService = paramService;
            _emevdService = emevdService;

            stateService.Subscribe(State.AppStart, OnAppStart);
            stateService.Subscribe(State.Loaded, OnGameLoaded);
            stateService.Subscribe(State.NotLoaded, OnGameNotLoaded);
            stateService.Subscribe(State.FirstLoaded, OnGameFirstLoaded);
            stateService.Subscribe(State.FadedIn, OnFadedIn);
            stateService.Subscribe(State.Attached, OnGameAttached);

            SaveCommand = new DelegateCommand(Save);
            TriggerNgCycleCommand = new DelegateCommand(TriggerNgCycle);
            OpenLevelUpCommand = new DelegateCommand(OpenLevelUp);
            OpenAllotCommand = new DelegateCommand(OpenAllot);
            AttunementCommand = new DelegateCommand(OpenAttunement);
            OpenPhysickCommand = new DelegateCommand(OpenPhysick);
            OpenChestCommand = new DelegateCommand(OpenChest);
            OpenGreatRunesCommand = new DelegateCommand(OpenGreatRunes);
            OpenAowCommand = new DelegateCommand(OpenAow);
            OpenAlterGarmentsCommand = new DelegateCommand(OpenAlterGarments);
            OpenUpgradeCommand = new DelegateCommand(OpenUpgrade);
            OpenSellCommand = new DelegateCommand(OpenSell);
            OpenRebirthCommand = new DelegateCommand(OpenRebirth);
            OpenShopSelectorCommand = new DelegateCommand(OpenShopSelector);
            OpenShopCommand = new DelegateCommand<ShopCommand>(OpenShop);
            MoveCamToPlayerCommand = new DelegateCommand(MoveCamToPlayer);
            MovePlayerToCamCommand = new DelegateCommand(MovePlayerToCam);
            UpgradeFlaskCommand = new DelegateCommand(UpgradeFlask);
            IncreaseChargesCommand = new DelegateCommand(IncreaseCharges);
            OpenMirrorCommand = new DelegateCommand(OpenMirror);
            OpenSpiritTuningCommand = new DelegateCommand(OpenSpiritTuning);
            QuitoutCommand = new DelegateCommand(() => _utilityService.Quitout());
            BreakNearbyObjectsCommand = new DelegateCommand(BreakNearbyObjects);

            _allShops = DataLoader.GetShops();
            FilteredShops = new ObservableCollection<ShopCommand>();

            RegisterHotkeys();
            ApplyPrefs();
        }

        #region Commands

        public ICommand SaveCommand { get; set; }
        public ICommand TriggerNgCycleCommand { get; set; }

        public ICommand OpenLevelUpCommand { get; set; }
        public ICommand OpenAllotCommand { get; set; }
        public ICommand AttunementCommand { get; set; }
        public ICommand OpenPhysickCommand { get; set; }
        public ICommand OpenChestCommand { get; set; }
        public ICommand OpenGreatRunesCommand { get; set; }
        public ICommand OpenAowCommand { get; set; }
        public ICommand OpenAlterGarmentsCommand { get; set; }
        public ICommand OpenUpgradeCommand { get; set; }
        public ICommand OpenSellCommand { get; set; }
        public ICommand OpenRebirthCommand { get; set; }
        public ICommand OpenShopSelectorCommand { get; set; }
        public ICommand OpenShopCommand { get; }
        public ICommand MoveCamToPlayerCommand { get; }
        public ICommand MovePlayerToCamCommand { get; }
        public ICommand UpgradeFlaskCommand { get; }
        public ICommand IncreaseChargesCommand { get; }
        public ICommand OpenMirrorCommand { get; }
        public ICommand QuitoutCommand { get; set; }
        public ICommand OpenSpiritTuningCommand { get; }
        public ICommand BreakNearbyObjectsCommand { get; }

        #endregion

        #region Properties

        private bool _isGameAttached;

        public bool IsGameAttached
        {
            get => _isGameAttached;
            set => SetProperty(ref _isGameAttached, value);
        }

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

        private bool _isNoClipEnabled;

        public bool IsNoClipEnabled
        {
            get => _isNoClipEnabled;
            set
            {
                if (!SetProperty(ref _isNoClipEnabled, value)) return;
                if (_isNoClipEnabled)
                {
                    _utilityService.WriteNoClipSpeed(NoClipSpeed);

                    _wasNoDeathEnabled = _playerViewModel.IsNoDeathEnabled;
                    _playerViewModel.IsNoDeathEnabled = true;

                    _wasTorrentNoDeathEnabled = _playerViewModel.IsTorrentNoDeathEnabled;
                    _playerViewModel.IsTorrentNoDeathEnabled = true;

                    _utilityService.ToggleNoClip(_isNoClipEnabled, IsNoClipKeyboardDisableEnabled);
                }
                else
                {
                    _utilityService.ToggleNoClip(_isNoClipEnabled, IsNoClipKeyboardDisableEnabled);

                    _playerViewModel.IsNoDeathEnabled = _wasNoDeathEnabled;
                    _playerViewModel.IsTorrentNoDeathEnabled = _wasTorrentNoDeathEnabled;
                }
            }
        }

        private float _noClipSpeedMultiplier = DefaultNoclipMultiplier;

        public float NoClipSpeed
        {
            get => _noClipSpeedMultiplier;
            set
            {
                if (SetProperty(ref _noClipSpeedMultiplier, value))
                {
                    if (!IsNoClipEnabled) return;
                    _utilityService.WriteNoClipSpeed(_noClipSpeedMultiplier);
                }
            }
        }

        private bool _isNoClipKeyboardDisableEnabled;

        public bool IsNoClipKeyboardDisableEnabled
        {
            get => _isNoClipKeyboardDisableEnabled;
            set
            {
                if (!SetProperty(ref _isNoClipKeyboardDisableEnabled, value)) return;
                if (IsNoClipEnabled)
                {
                    _utilityService.ToggleNoclipKeyboardHook(_isNoClipKeyboardDisableEnabled);
                }

                SettingsManager.Default.IsNoClipKeyboardDisabled = _isNoClipKeyboardDisableEnabled;
                SettingsManager.Default.Save();
            }
        }

        private bool _isCombatMapEnabled;

        public bool IsCombatMapEnabled
        {
            get => _isCombatMapEnabled;
            set
            {
                if (!SetProperty(ref _isCombatMapEnabled, value)) return;
                _utilityService.ToggleCombatMap(_isCombatMapEnabled);
            }
        }

        private bool _isDungeonWarpEnabled;

        public bool IsDungeonWarpEnabled
        {
            get => _isDungeonWarpEnabled;
            set
            {
                if (!SetProperty(ref _isDungeonWarpEnabled, value)) return;
                if (_isDungeonWarpEnabled && AreOptionsEnabled)
                {
                    var playerIns = _playerService.GetPlayerIns();
                    foreach (var disableGraceWarpId in DisableGraceWarpIds)
                    {
                        _spEffectService.RemoveSpEffect(playerIns, disableGraceWarpId);
                    }
                }

                _utilityService.ToggleDungeonWarp(_isDungeonWarpEnabled);
            }
        }

        private float _gameSpeed;

        public float GameSpeed
        {
            get => _gameSpeed;
            set
            {
                if (SetProperty(ref _gameSpeed, value))
                {
                    _utilityService.SetSpeed(value);
                    if (IsRememberSpeedEnabled && Math.Abs(value - DefaultGameSpeed) > Epsilon)
                    {
                        SettingsManager.Default.GameSpeed = value;
                    }
                }
            }
        }

        private int _fps;

        public int Fps
        {
            get => _fps;
            set
            {
                if (SetProperty(ref _fps, value))
                {
                    _utilityService.SetFps(_fps);
                }
            }
        }

        private bool _isRememberSpeedEnabled;

        public bool IsRememberSpeedEnabled
        {
            get => _isRememberSpeedEnabled;
            set
            {
                if (SetProperty(ref _isRememberSpeedEnabled, value))
                {
                    if (_isRememberSpeedEnabled)
                    {
                        SettingsManager.Default.RememberGameSpeed = _isRememberSpeedEnabled;

                        if (Math.Abs(GameSpeed - DefaultGameSpeed) > Epsilon)
                        {
                            SettingsManager.Default.GameSpeed = GameSpeed;
                        }
                    }
                    else
                    {
                        SettingsManager.Default.GameSpeed = DefaultGameSpeed;
                        SettingsManager.Default.RememberGameSpeed = _isRememberSpeedEnabled;
                    }
                }
            }
        }

        private bool _isFreeCamEnabled;

        public bool IsFreeCamEnabled
        {
            get => _isFreeCamEnabled;
            set
            {
                if (!SetProperty(ref _isFreeCamEnabled, value)) return;
                if (_isFreeCamEnabled)
                {
                    IsNoClipEnabled = false;
                }
                else
                {
                    _isPlayerMovementEnabled = false;
                    OnPropertyChanged(nameof(IsPlayerMovementEnabled));
                }

                _utilityService.ToggleFreeCam(_isFreeCamEnabled);
            }
        }

        private bool _isPlayerMovementEnabled;

        public bool IsPlayerMovementEnabled
        {
            get => _isPlayerMovementEnabled;
            set
            {
                if (!SetProperty(ref _isPlayerMovementEnabled, value)) return;
                if (!IsFreeCamEnabled) return;
                _utilityService.TogglePlayerMovementForFreeCam(_isPlayerMovementEnabled);
            }
        }

        private bool _isFreezeWorldEnabled;

        public bool IsFreezeWorldEnabled
        {
            get => _isFreezeWorldEnabled;
            set
            {
                if (!SetProperty(ref _isFreezeWorldEnabled, value)) return;
                _utilityService.ToggleFreezeWorld(_isFreezeWorldEnabled);
            }
        }

        private bool _isGuaranteedDropEnabled;

        public bool IsGuaranteedDropEnabled
        {
            get => _isGuaranteedDropEnabled;
            set
            {
                if (!SetProperty(ref _isGuaranteedDropEnabled, value)) return;
                _utilityService.ToggleGuaranteedDrop(_isGuaranteedDropEnabled);
            }
        }

        private bool _isDrawHitboxEnabled;

        public bool IsDrawHitboxEnabled
        {
            get => _isDrawHitboxEnabled;
            set
            {
                if (!SetProperty(ref _isDrawHitboxEnabled, value)) return;
                _utilityService.ToggleDrawHitbox(_isDrawHitboxEnabled);
            }
        }

        private bool _isDrawLowHitEnabled;

        public bool IsDrawLowHitEnabled
        {
            get => _isDrawLowHitEnabled;
            set
            {
                if (!SetProperty(ref _isDrawLowHitEnabled, value)) return;
                _utilityService.SetColDrawMode(_isDrawLowHitEnabled ? ColDrawMode : 0);
                _utilityService.ToggleDrawLowHit(_isDrawLowHitEnabled);
            }
        }

        private bool _isDrawHighHitEnabled;

        public bool IsDrawHighHitEnabled
        {
            get => _isDrawHighHitEnabled;
            set
            {
                if (!SetProperty(ref _isDrawHighHitEnabled, value)) return;
                _utilityService.SetColDrawMode(_isDrawHighHitEnabled ? ColDrawMode : 0);
                _utilityService.ToggleDrawHighHit(_isDrawHighHitEnabled);
            }
        }

        private int _colDrawMode = 1;

        public int ColDrawMode
        {
            get => _colDrawMode;
            set
            {
                if (!SetProperty(ref _colDrawMode, value)) return;
                if (!IsDrawHighHitEnabled && !IsDrawLowHitEnabled) return;
                _utilityService.SetColDrawMode(_colDrawMode);
            }
        }

        private bool _isDrawRagdollEnabled;

        public bool IsDrawRagdollsEnabled
        {
            get => _isDrawRagdollEnabled;
            set
            {
                if (!SetProperty(ref _isDrawRagdollEnabled, value)) return;
                _utilityService.ToggleDrawRagdolls(_isDrawRagdollEnabled);
            }
        }

        private bool _isDrawPoiseBarsEnabled;

        public bool IsDrawPoiseBarsEnabled
        {
            get => _isDrawPoiseBarsEnabled;
            set
            {
                if (!SetProperty(ref _isDrawPoiseBarsEnabled, value)) return;

                if (_isDrawPoiseBarsEnabled)
                {
                    _utilityService.PatchDebugFont();
                }

                _utilityService.ToggleDrawPoiseBars(_isDrawPoiseBarsEnabled);
            }
        }

        private bool _isDrawPlayerSoundEnabled;

        public bool IsDrawPlayerSoundEnabled
        {
            get => _isDrawPlayerSoundEnabled;
            set
            {
                if (!SetProperty(ref _isDrawPlayerSoundEnabled, value)) return;
                if (_isDrawPlayerSoundEnabled)
                {
                    _utilityService.PatchDebugFont();
                }

                _utilityService.TogglePlayerSound(_isDrawPlayerSoundEnabled);
            }
        }

        private bool _isDrawMapTiles1Enabled;

        public bool IsDrawMapTiles1Enabled
        {
            get => _isDrawMapTiles1Enabled;
            set
            {
                if (!SetProperty(ref _isDrawMapTiles1Enabled, value)) return;
                _utilityService.ToggleDrawMapTiles1(_isDrawMapTiles1Enabled);
            }
        }

        private bool _isDrawMapTiles2Enabled;

        public bool IsDrawMapTiles2Enabled
        {
            get => _isDrawMapTiles2Enabled;
            set
            {
                if (!SetProperty(ref _isDrawMapTiles2Enabled, value)) return;
                _utilityService.PatchDebugFont();
                _utilityService.ToggleDrawMapTiles2(_isDrawMapTiles2Enabled);
            }
        }

        private bool _isDrawMiniMapEnabled;

        public bool IsDrawMiniMapEnabled
        {
            get => _isDrawMiniMapEnabled;
            set
            {
                if (!SetProperty(ref _isDrawMiniMapEnabled, value)) return;
                _utilityService.PatchDebugFont();
                _utilityService.ToggleDrawMiniMap(_isDrawMiniMapEnabled);
            }
        }

        private bool _isDrawTilesOnMapEnabled;

        public bool IsDrawTilesOnMapEnabled
        {
            get => _isDrawTilesOnMapEnabled;
            set
            {
                if (!SetProperty(ref _isDrawTilesOnMapEnabled, value)) return;
                _utilityService.PatchDebugFont();
                _utilityService.ToggleDrawTilesOnMap(_isDrawTilesOnMapEnabled);
            }
        }

        private bool _isHideCharactersEnabled;

        public bool IsHideCharactersEnabled
        {
            get => _isHideCharactersEnabled;
            set
            {
                if (!SetProperty(ref _isHideCharactersEnabled, value)) return;
                _utilityService.ToggleHideChr(_isHideCharactersEnabled);
            }
        }

        private bool _isHideMapEnabled;

        public bool IsHideMapEnabled
        {
            get => _isHideMapEnabled;
            set
            {
                if (!SetProperty(ref _isHideMapEnabled, value)) return;
                _utilityService.ToggleHideMap(_isHideMapEnabled);
            }
        }

        private string _shopsSearchText = string.Empty;

        public string ShopsSearchText
        {
            get => _shopsSearchText;
            set
            {
                if (SetProperty(ref _shopsSearchText, value))
                {
                    ApplyFilter();
                }
            }
        }

        public ObservableCollection<ShopCommand> FilteredShops { get; }

        private ShopCommand _selectedShop;

        public ShopCommand SelectedShop
        {
            get => _selectedShop;
            set => SetProperty(ref _selectedShop, value);
        }

        private bool _isShowFullShopLineupEnabled;

        public bool IsShowFullShopLineupEnabled
        {
            get => _isShowFullShopLineupEnabled;
            set
            {
                if (!SetProperty(ref _isShowFullShopLineupEnabled, value)) return;
                _utilityService.ToggleFullShopLineup(_isShowFullShopLineupEnabled);
            }
        }

        private bool _isDisableCutscenesEnabled;

        public bool IsDisableCutscenesEnabled
        {
            get => _isDisableCutscenesEnabled;
            set
            {
                if (!SetProperty(ref _isDisableCutscenesEnabled, value)) return;
                _utilityService.ToggleDisableCutscenes(_isDisableCutscenesEnabled);
            }
        }

        private bool _isBlockSaveOverwriteEnabled;

        public bool IsBlockSaveOverwriteEnabled
        {
            get => _isBlockSaveOverwriteEnabled;
            set
            {
                if (!SetProperty(ref _isBlockSaveOverwriteEnabled, value)) return;
                SettingsManager.Default.BlockSaveOverwrite = _isBlockSaveOverwriteEnabled;
                SettingsManager.Default.Save();
                if (IsGameAttached) _utilityService.ToggleBlockSaveOverwrite(_isBlockSaveOverwriteEnabled);
            }
        }

        private bool _isUpgradingFlask;

        public bool IsUpgradingFlask
        {
            get => _isUpgradingFlask;
            set => SetProperty(ref _isUpgradingFlask, value);
        }

        private bool _isIncreasingCharges;

        public bool IsIncreasingCharges
        {
            get => _isIncreasingCharges;
            set => SetProperty(ref _isIncreasingCharges, value);
        }

        private const float FastGameSpeed = 7f;
        private bool _is7xSpeedActive;

        private void Toggle7xSpeed()
        {
            if (!AreOptionsEnabled) return;

            if (_is7xSpeedActive)
            {
                SetSpeed(DefaultGameSpeed);
                _is7xSpeedActive = false;
            }
            else
            {
                SetSpeed(FastGameSpeed);
                _is7xSpeedActive = true;
            }
        }

        private bool _isNoUpgradeCostEnabled;

        public bool IsNoUpgradeCostEnabled
        {
            get => _isNoUpgradeCostEnabled;
            set
            {
                if (!SetProperty(ref _isNoUpgradeCostEnabled, value)) return;

                _ = Task.Run(() =>
                {
                    var (equipMtrlSetParamTableIndex, equipMtrlSetParamSlotIndex) =
                        ParamIndices.All["EquipMtrlSetParam"];
                    var (reinforceParamWeaponTableIndex, reinforceParamWeaponSlotIndex) =
                        ParamIndices.All["ReinforceParamWeapon"];

                    var ids = _equipMtrlUpgrades.Select(e => e.Id).ToList();
                    var equipRowSize =
                        _paramService.GetRowSize(equipMtrlSetParamTableIndex, equipMtrlSetParamSlotIndex);
                    var reinforceRowSize =
                        _paramService.GetRowSize(reinforceParamWeaponTableIndex, reinforceParamWeaponSlotIndex);

                    if (_isNoUpgradeCostEnabled)
                    {
                        foreach (var entry in _equipMtrlUpgrades)
                        {
                            if (!_originalEquipMtrlUpgradeMaterials.ContainsKey(entry.Id))
                                _originalEquipMtrlUpgradeMaterials[entry.Id] = (entry.Material, entry.ItemNum);
                        }

                        _originalReinforcePriceRate ??= _paramService.ReadFieldFromAllRows(
                            reinforceParamWeaponTableIndex, reinforceParamWeaponSlotIndex, ReinforcePriceRateOffset,
                            sizeof(float));
                        _originalBaseChangePriceRate ??= _paramService.ReadFieldFromAllRows(
                            reinforceParamWeaponTableIndex, reinforceParamWeaponSlotIndex, BaseChangePriceRateOffset,
                            sizeof(float));

                        _paramService.WriteFieldsToSpecificRows(equipMtrlSetParamTableIndex, equipMtrlSetParamSlotIndex,
                            ids, MaterialId01Offset, BitConverter.GetBytes(-1), equipRowSize);
                        _paramService.WriteFieldsToSpecificRows(equipMtrlSetParamTableIndex, equipMtrlSetParamSlotIndex,
                            ids, ItemNum01Offset, BitConverter.GetBytes(-1), equipRowSize);
                        _paramService.WriteFieldToAllRows(reinforceParamWeaponTableIndex, reinforceParamWeaponSlotIndex,
                            ReinforcePriceRateOffset, BitConverter.GetBytes(0f), reinforceRowSize);
                        _paramService.WriteFieldToAllRows(reinforceParamWeaponTableIndex, reinforceParamWeaponSlotIndex,
                            BaseChangePriceRateOffset, BitConverter.GetBytes(0f), reinforceRowSize);
                    }
                    else
                    {
                        var materialRestoreIds = _originalEquipMtrlUpgradeMaterials.ToDictionary(
                            kvp => kvp.Key,
                            kvp => BitConverter.GetBytes(kvp.Value.Material)
                        );
                        var itemNumRestoreIds = _originalEquipMtrlUpgradeMaterials.ToDictionary(
                            kvp => kvp.Key,
                            kvp => BitConverter.GetBytes(kvp.Value.ItemNum)
                        );


                        _paramService.RestoreFieldsToSpecificRows(equipMtrlSetParamTableIndex,
                            equipMtrlSetParamSlotIndex, materialRestoreIds, MaterialId01Offset, equipRowSize);
                        _paramService.RestoreFieldsToSpecificRows(equipMtrlSetParamTableIndex,
                            equipMtrlSetParamSlotIndex, itemNumRestoreIds, ItemNum01Offset, equipRowSize);
                        _paramService.RestoreFieldToAllRows(reinforceParamWeaponTableIndex,
                            reinforceParamWeaponSlotIndex, ReinforcePriceRateOffset, _originalReinforcePriceRate,
                            reinforceRowSize);
                        _paramService.RestoreFieldToAllRows(reinforceParamWeaponTableIndex,
                            reinforceParamWeaponSlotIndex, BaseChangePriceRateOffset, _originalBaseChangePriceRate,
                            reinforceRowSize);
                    }
                });
            }
        }

        private bool _isAllDiscardableEnabled;

        public bool IsAllDiscardableEnabled
        {
            get => _isAllDiscardableEnabled;

            set
            {
                if (!SetProperty(ref _isAllDiscardableEnabled, value)) return;
                _ = Task.Run(() =>
                {
                    var (accessoryTable, accessorySlot) = ParamIndices.All["EquipParamAccessory"];
                    var (gemTable, gemSlot) = ParamIndices.All["EquipParamGem"];
                    var (goodsTable, goodsSlot) = ParamIndices.All["EquipParamGoods"];
                    var (protectorTable, protectorSlot) = ParamIndices.All["EquipParamProtector"];
                    var (weaponTable, weaponSlot) = ParamIndices.All["EquipParamWeapon"];

                    var goodsRowSize = _paramService.GetRowSize(goodsTable, goodsSlot);
                    var weaponRowSize = _paramService.GetRowSize(weaponTable, weaponSlot);
                    var protectorRowSize = _paramService.GetRowSize(protectorTable, protectorSlot);
                    var accessoryRowSize = _paramService.GetRowSize(accessoryTable, accessorySlot);
                    var gemRowSize = _paramService.GetRowSize(gemTable, gemSlot);

                    if (_isAllDiscardableEnabled)
                    {
                        _originalGoodsDiscard ??= _paramService.ReadFieldFromAllRows(goodsTable, goodsSlot,
                            EquipParamGoodsDiscardOffset, sizeof(byte));
                        _originalWeaponDiscard ??= _paramService.ReadFieldFromAllRows(weaponTable, weaponSlot,
                            EquipParamWeaponDiscardOffset, sizeof(byte));
                        _originalProtectorDiscard ??= _paramService.ReadFieldFromAllRows(protectorTable, protectorSlot,
                            EquipParamProtectorDiscardOffset, sizeof(byte));
                        _originalAccessoryDiscard ??= _paramService.ReadFieldFromAllRows(accessoryTable, accessorySlot,
                            EquipParamAccessoryDiscardOffset, sizeof(byte));
                        _originalGemDiscard ??= _paramService.ReadFieldFromAllRows(gemTable, gemSlot,
                            EquipParamGemDiscardOffset, sizeof(byte));

                        _paramService.WriteFieldBitToAllRows(goodsTable, goodsSlot,
                            EquipParamGoodsDiscardOffset, SetBitInAll(_originalGoodsDiscard, 0x8, true),
                            goodsRowSize);
                        _paramService.WriteFieldBitToAllRows(weaponTable, weaponSlot,
                            EquipParamWeaponDiscardOffset, SetBitInAll(_originalWeaponDiscard, 0x2, true),
                            weaponRowSize);
                        _paramService.WriteFieldBitToAllRows(protectorTable, protectorSlot,
                            EquipParamProtectorDiscardOffset, SetBitInAll(_originalProtectorDiscard, 0x1, true),
                            protectorRowSize);
                        _paramService.WriteFieldBitToAllRows(accessoryTable, accessorySlot,
                            EquipParamAccessoryDiscardOffset, SetBitInAll(_originalAccessoryDiscard, 0x8, true),
                            accessoryRowSize);
                        _paramService.WriteFieldBitToAllRows(gemTable, gemSlot,
                            EquipParamGemDiscardOffset,
                            SetBitInAll(_originalGemDiscard, 0x1, true), gemRowSize);
                    }
                    else
                    {
                        _paramService.RestoreFieldBitToAllRows(goodsTable, goodsSlot,
                            EquipParamGoodsDiscardOffset, _originalGoodsDiscard, goodsRowSize);
                        _paramService.RestoreFieldBitToAllRows(weaponTable, weaponSlot,
                            EquipParamWeaponDiscardOffset, _originalWeaponDiscard, weaponRowSize);
                        _paramService.RestoreFieldBitToAllRows(protectorTable, protectorSlot,
                            EquipParamProtectorDiscardOffset, _originalProtectorDiscard, protectorRowSize);
                        _paramService.RestoreFieldBitToAllRows(accessoryTable, accessorySlot,
                            EquipParamAccessoryDiscardOffset, _originalAccessoryDiscard, accessoryRowSize);
                        _paramService.RestoreFieldBitToAllRows(gemTable, gemSlot,
                            EquipParamGemDiscardOffset,
                            _originalGemDiscard, gemRowSize);
                    }
                });
            }
        }

        #endregion

        #region Public Methods

        public void SetSpeed(float value) => GameSpeed = value;

        #endregion

        #region Private Methods

        private void OnAppStart()
        {
            IsNoClipKeyboardDisableEnabled = SettingsManager.Default.IsNoClipKeyboardDisabled;
            _isBlockSaveOverwriteEnabled = SettingsManager.Default.BlockSaveOverwrite;
            OnPropertyChanged(nameof(IsBlockSaveOverwriteEnabled));
        }

        private void OnGameAttached()
        {
            IsGameAttached = true;
            if (IsBlockSaveOverwriteEnabled) _utilityService.ToggleBlockSaveOverwrite(true);
            GameSpeed = _utilityService.GetSpeed();
            Fps = _utilityService.GetFps();
        }

        private void OnGameLoaded()
        {
            AreOptionsEnabled = true;
            
            if (IsDungeonWarpEnabled)
            {
                var playerIns = _playerService.GetPlayerIns();
                foreach (var disableGraceWarpId in DisableGraceWarpIds)
                {
                    _spEffectService.RemoveSpEffect(playerIns, disableGraceWarpId);
                }
            }

            if (IsDrawHitboxEnabled) _utilityService.ToggleDrawHitbox(true);
            if (IsDrawPoiseBarsEnabled)
            {
                _utilityService.PatchDebugFont();
                _utilityService.ToggleDrawPoiseBars(true);
            }

            if (IsDrawMapTiles1Enabled) _utilityService.ToggleDrawMapTiles1(true);
            if (IsDrawMapTiles2Enabled)
            {
                _utilityService.PatchDebugFont();
                _utilityService.ToggleDrawMapTiles2(true);
            }

            if (IsHideCharactersEnabled) _utilityService.ToggleHideChr(true);
            if (IsHideMapEnabled) _utilityService.ToggleHideMap(true);
            if (IsDrawRagdollsEnabled) _utilityService.ToggleDrawRagdolls(true);

            _ezStateService.RequestNewNpcTalk();
        }

        private void OnGameNotLoaded()
        {
            AreOptionsEnabled = false;
            IsFreeCamEnabled = false;
            if (IsDrawLowHitEnabled)
            {
                _utilityService.ToggleDrawLowHit(false);
                _utilityService.SetColDrawMode(0);
            }

            if (IsDrawHighHitEnabled)
            {
                _utilityService.ToggleDrawHighHit(false);
                _utilityService.SetColDrawMode(0);
            }
        }

        private void OnGameFirstLoaded()
        {
            if (IsCombatMapEnabled) _utilityService.ToggleCombatMap(true);
            if (IsDungeonWarpEnabled) _utilityService.ToggleDungeonWarp(true);
            if (IsGuaranteedDropEnabled) _utilityService.ToggleGuaranteedDrop(true);
            if (IsShowFullShopLineupEnabled) _utilityService.ToggleFullShopLineup(true);
            if (IsDisableCutscenesEnabled) _utilityService.ToggleDisableCutscenes(true);
            if (IsDrawPlayerSoundEnabled)
            {
                _utilityService.PatchDebugFont();
                _utilityService.TogglePlayerSound(true);
            }

            if (IsDrawMiniMapEnabled)
            {
                _utilityService.PatchDebugFont();
                _utilityService.ToggleDrawMiniMap(true);
            }

            if (IsDrawTilesOnMapEnabled)
            {
                _utilityService.PatchDebugFont();
                _utilityService.ToggleDrawTilesOnMap(true);
            }

            IsDlcAvailable = _dlcService.IsDlcAvailable;
        }

        private void OnFadedIn()
        {
            if (IsDrawLowHitEnabled)
            {
                _utilityService.ToggleDrawLowHit(true);
                _utilityService.SetColDrawMode(ColDrawMode);
            }

            if (IsDrawHighHitEnabled)
            {
                _utilityService.ToggleDrawHighHit(true);
                _utilityService.SetColDrawMode(ColDrawMode);
            }
        }

        private void RegisterHotkeys()
        {
            _hotkeyManager.RegisterAction(HotkeyActions.Noclip, () => { IsNoClipEnabled = !IsNoClipEnabled; });
            _hotkeyManager.RegisterAction(HotkeyActions.IncreaseNoClipSpeed, () =>
            {
                if (IsNoClipEnabled) NoClipSpeed = Math.Min(5, NoClipSpeed + 0.50f);
            });

            _hotkeyManager.RegisterAction(HotkeyActions.DecreaseNoClipSpeed, () =>
            {
                if (IsNoClipEnabled) NoClipSpeed = Math.Max(0.5f, NoClipSpeed - 0.50f);
            });

            _hotkeyManager.RegisterAction(HotkeyActions.ForceSave, () => _utilityService.ForceSave());
            _hotkeyManager.RegisterAction(HotkeyActions.ToggleGameSpeed, ToggleSpeed);
            _hotkeyManager.RegisterAction(HotkeyActions.ToggleSevenSpeed, Toggle7xSpeed);
            _hotkeyManager.RegisterAction(HotkeyActions.IncreaseGameSpeed,
                () => SetSpeed(Math.Min(10, GameSpeed + 0.50f)));
            _hotkeyManager.RegisterAction(HotkeyActions.DecreaseGameSpeed,
                () => SetSpeed(Math.Max(0.5f, GameSpeed - 0.50f)));

            _hotkeyManager.RegisterAction(HotkeyActions.ToggleFreeCam, () => IsFreeCamEnabled = !IsFreeCamEnabled);
            _hotkeyManager.RegisterAction(HotkeyActions.ToggleFreezeWorld,
                () => IsFreezeWorldEnabled = !IsFreezeWorldEnabled);
            _hotkeyManager.RegisterAction(HotkeyActions.MoveCamToPlayer, () =>
            {
                if (!IsFreeCamEnabled) return;
                MoveCamToPlayer();
            });
            _hotkeyManager.RegisterAction(HotkeyActions.MovePlayerToCam, () =>
            {
                if (!IsFreeCamEnabled) return;
                MovePlayerToCam();
            });
            _hotkeyManager.RegisterAction(HotkeyActions.DrawHitbox, () => IsDrawHitboxEnabled = !IsDrawHitboxEnabled);
            _hotkeyManager.RegisterAction(HotkeyActions.DrawPlayerSound,
                () => IsDrawPlayerSoundEnabled = !IsDrawPlayerSoundEnabled);
            _hotkeyManager.RegisterAction(HotkeyActions.DrawRagdolls,
                () => IsDrawRagdollsEnabled = !IsDrawRagdollsEnabled);
            _hotkeyManager.RegisterAction(HotkeyActions.DrawLowHit, () => IsDrawLowHitEnabled = !IsDrawLowHitEnabled);
            _hotkeyManager.RegisterAction(HotkeyActions.DrawHighHit,
                () => IsDrawHighHitEnabled = !IsDrawHighHitEnabled);
            _hotkeyManager.RegisterAction(HotkeyActions.LevelUp, () => SafeExecute(OpenLevelUp));
            _hotkeyManager.RegisterAction(HotkeyActions.AllotFlasks, () => SafeExecute(OpenAllot));
            _hotkeyManager.RegisterAction(HotkeyActions.MemorizeSpells, () => SafeExecute(OpenAttunement));
            _hotkeyManager.RegisterAction(HotkeyActions.MixPhysick, () => SafeExecute(OpenPhysick));
            _hotkeyManager.RegisterAction(HotkeyActions.OpenChest, () => SafeExecute(OpenChest));
            _hotkeyManager.RegisterAction(HotkeyActions.GreatRunes, () => SafeExecute(OpenGreatRunes));
            _hotkeyManager.RegisterAction(HotkeyActions.AshesOfWar, () => SafeExecute(OpenAow));
            _hotkeyManager.RegisterAction(HotkeyActions.AlterGarments, () => SafeExecute(OpenAlterGarments));
            _hotkeyManager.RegisterAction(HotkeyActions.Upgrade, () => SafeExecute(OpenUpgrade));
            _hotkeyManager.RegisterAction(HotkeyActions.Sell, () => SafeExecute(OpenSell));
            _hotkeyManager.RegisterAction(HotkeyActions.Rebirth, () => SafeExecute(OpenRebirth));
            _hotkeyManager.RegisterAction(HotkeyActions.UpgradeFlask,
                () => SafeExecuteIfNotBusy(UpgradeFlask, IsUpgradingFlask));
            _hotkeyManager.RegisterAction(HotkeyActions.IncreaseFlaskCharges,
                () => SafeExecuteIfNotBusy(IncreaseCharges, IsIncreasingCharges));
            _hotkeyManager.RegisterAction(HotkeyActions.OpenShopWindow, OpenShopSelector);
            _hotkeyManager.RegisterAction(HotkeyActions.ToggleFreeCamPlayerMovement, () =>
            {
                if (!IsFreeCamEnabled) return;
                IsPlayerMovementEnabled = !IsPlayerMovementEnabled;
            });
            _hotkeyManager.RegisterAction(HotkeyActions.DrawPoiseBars,
                () => IsDrawPoiseBarsEnabled = !IsDrawPoiseBarsEnabled);
            _hotkeyManager.RegisterAction(HotkeyActions.Set20Fps, () => GameAttachedExecute(() => Fps = 20));
            _hotkeyManager.RegisterAction(HotkeyActions.Set30Fps, () => GameAttachedExecute(() => Fps = 30));
            _hotkeyManager.RegisterAction(HotkeyActions.Set60Fps, () => GameAttachedExecute(() => Fps = 60));
            _hotkeyManager.RegisterAction(HotkeyActions.Set90Fps, () => GameAttachedExecute(() => Fps = 90));
            _hotkeyManager.RegisterAction(HotkeyActions.Set120Fps, () => GameAttachedExecute(() => Fps = 120));
            _hotkeyManager.RegisterAction(HotkeyActions.Set180Fps, () => GameAttachedExecute(() => Fps = 180));
            _hotkeyManager.RegisterAction(HotkeyActions.Set240Fps, () => GameAttachedExecute(() => Fps = 240));
            _hotkeyManager.RegisterAction(HotkeyActions.NoUpgradeCost,
                () => SafeExecute(() => { IsNoUpgradeCostEnabled = !IsNoUpgradeCostEnabled; }));
            _hotkeyManager.RegisterAction(HotkeyActions.AllDiscardable,
                () => SafeExecute(() => { IsAllDiscardableEnabled = !IsAllDiscardableEnabled; }));
            _hotkeyManager.RegisterAction(HotkeyActions.OpenMapInCombat,
                () => _isCombatMapEnabled = !IsCombatMapEnabled);
            _hotkeyManager.RegisterAction(HotkeyActions.WarpInDungeons,
                () => _isDungeonWarpEnabled = !IsDungeonWarpEnabled);
            _hotkeyManager.RegisterAction(HotkeyActions.ToggleNextNgCycle, () => TriggerNgCycle());
            _hotkeyManager.RegisterAction(HotkeyActions.DropRate,
                () => _isGuaranteedDropEnabled = !IsGuaranteedDropEnabled);
            _hotkeyManager.RegisterAction(HotkeyActions.DrawMapTiles1,
                () => _isDrawMapTiles1Enabled = !IsDrawMapTiles1Enabled);
            _hotkeyManager.RegisterAction(HotkeyActions.DrawMapTiles2,
                () => _isDrawMapTiles2Enabled = !IsDrawMapTiles2Enabled);
            _hotkeyManager.RegisterAction(HotkeyActions.DrawMiniMap,
                () => _isDrawMiniMapEnabled = !IsDrawMiniMapEnabled);
            _hotkeyManager.RegisterAction(HotkeyActions.DrawTilesOnWorldMap,
                () => _isDrawMapTiles1Enabled = !IsDrawMapTiles1Enabled);
            _hotkeyManager.RegisterAction(HotkeyActions.HideMap, () => _isHideMapEnabled = !IsHideMapEnabled);
            _hotkeyManager.RegisterAction(HotkeyActions.HideCharacters,
                () => _isHideCharactersEnabled = !IsHideCharactersEnabled);
            _hotkeyManager.RegisterAction(HotkeyActions.OpenMirror, () => SafeExecute(OpenMirror));
            _hotkeyManager.RegisterAction(HotkeyActions.DisableKbForNoClip,
                () => _isNoClipKeyboardDisableEnabled = !IsNoClipKeyboardDisableEnabled);
            _hotkeyManager.RegisterAction(HotkeyActions.Quitout, () => _utilityService.Quitout());
            _hotkeyManager.RegisterAction(HotkeyActions.OpenSpiritTuning, () => SafeExecute(OpenSpiritTuning));
            _hotkeyManager.RegisterAction(HotkeyActions.DisableKbForNoClip,
                () => _isNoClipKeyboardDisableEnabled = !IsNoClipKeyboardDisableEnabled);
            _hotkeyManager.RegisterAction(HotkeyActions.BreakNearbyObjects, () => SafeExecute(BreakNearbyObjects));
        }

        private void GameAttachedExecute(Action action)
        {
            if (!IsGameAttached) return;
            action();
        }

        private void SafeExecute(Action action)
        {
            if (!AreOptionsEnabled) return;
            action();
        }

        private void SafeExecuteIfNotBusy(Action action, bool isBusy)
        {
            if (!AreOptionsEnabled || isBusy) return;
            action();
        }

        private void ApplyPrefs()
        {
            _isRememberSpeedEnabled = SettingsManager.Default.RememberGameSpeed;
            OnPropertyChanged(nameof(IsRememberSpeedEnabled));
            if (_isRememberSpeedEnabled) _desiredGameSpeed = SettingsManager.Default.GameSpeed;
        }

        private void Save() => _utilityService.ForceSave();
        private void TriggerNgCycle() => _utilityService.TriggerNewNgCycle();

        private void ToggleSpeed()
        {
            if (!IsGameAttached) return;

            if (!IsApproximately(GameSpeed, DefaultGameSpeed))
            {
                _desiredGameSpeed = GameSpeed;
                SetSpeed(DefaultGameSpeed);
            }
            else if (_desiredGameSpeed >= 0)
            {
                SetSpeed(_desiredGameSpeed);
            }
        }

        private bool IsApproximately(float a, float b)
        {
            return Math.Abs(a - b) < Epsilon;
        }

        private void OpenLevelUp() => _ezStateService.ExecuteTalkCommand(EzState.TalkCommands.LevelUp);
        private void OpenAllot() => _ezStateService.ExecuteTalkCommand(EzState.TalkCommands.OpenAllot);

        private void OpenAttunement() =>
            _ezStateService.ExecuteTalkCommand(EzState.TalkCommands.OpenAttunement);

        private void OpenPhysick() => _ezStateService.ExecuteTalkCommand(EzState.TalkCommands.OpenPhysick);
        private void OpenChest() => _ezStateService.ExecuteTalkCommand(EzState.TalkCommands.OpenChest);

        private void OpenGreatRunes() =>
            _ezStateService.ExecuteTalkCommand(EzState.TalkCommands.OpenGreatRunes);

        private void OpenAow() => _ezStateService.ExecuteTalkCommand(EzState.TalkCommands.OpenAow);

        private void OpenAlterGarments() =>
            _ezStateService.ExecuteTalkCommand(EzState.TalkCommands.OpenAlterGarments);

        private void OpenRebirth() => _ezStateService.ExecuteTalkCommand(EzState.TalkCommands.Rebirth);

        private void OpenMirror() => _ezStateService.ExecuteTalkCommand(EzState.TalkCommands.OpenMirror);

        private void OpenSpiritTuning() => _ezStateService.ExecuteTalkCommand(EzState.TalkCommands.OpenSpiritTuning);

        private void OpenUpgrade()
        {
            foreach (var upgradeMenuFlag in EzState.TalkCommands.UpgradeMenuFlags)
            {
                _ezStateService.ExecuteTalkCommand(upgradeMenuFlag);
            }

            _ezStateService.ExecuteTalkCommand(EzState.TalkCommands.OpenUpgrade);
        }

        private void OpenSell()
        {
            var playerHandle = _playerService.GetHandle();
            _ezStateService.ExecuteTalkCommand(EzState.TalkCommands.OpenSell, playerHandle);
        }

        private void OpenShopSelector()
        {
            if (!AreOptionsEnabled) return;
            if (_shopSelectorWindow != null && _shopSelectorWindow.IsVisible)
            {
                _shopSelectorWindow.Activate();
                return;
            }

            _shopSelectorWindow = new ShopSelectorWindow
            {
                DataContext = this
            };

            ApplyFilter();
            _shopSelectorWindow.Closed += (sender, args) => _shopSelectorWindow = null;
            _shopSelectorWindow.Show();
        }

        private void ApplyFilter()
        {
            FilteredShops.Clear();

            var filtered = _allShops.AsEnumerable();

            if (!IsDlcAvailable)
            {
                filtered = filtered.Where(s => !s.IsDlc);
            }

            if (!string.IsNullOrWhiteSpace(ShopsSearchText))
            {
                var searchLower = ShopsSearchText.ToLowerInvariant();
                filtered = filtered.Where(s =>
                    s.Name.ToLowerInvariant().Contains(searchLower));
            }

            foreach (var shop in filtered)
            {
                FilteredShops.Add(shop);
            }
        }

        private void OpenShop(ShopCommand shop) => _ezStateService.ExecuteTalkCommand(shop.Command);

        private void MoveCamToPlayer() => _utilityService.MoveCamToPlayer();
        private void MovePlayerToCam() => _utilityService.MovePlayerToCam();

        private async void UpgradeFlask()
        {
            IsUpgradingFlask = true;
            try
            {
                await _flaskService.TryUpgradeFlask();
            }
            finally
            {
                IsUpgradingFlask = false;
            }
        }

        private async void IncreaseCharges()
        {
            IsIncreasingCharges = true;
            try
            {
                await _flaskService.TryIncreaseCharges();
            }
            finally
            {
                IsIncreasingCharges = false;
            }
        }

        private static List<byte[]> SetBitInAll(List<byte[]> originals, int mask, bool set)
        {
            var result = new List<byte[]>(originals.Count);
            foreach (var b in originals)
            {
                byte val = set ? (byte)(b[0] | mask) : (byte)(b[0] & ~mask);
                result.Add(new byte[] { val });
            }

            return result;
        }

        private void PatchShackleAtkParam()
        {
            var (tableIndex, slotIndex) = ParamIndices.All["AtkParam_Pc"];

            nint row = _paramService.GetParamRow(tableIndex, slotIndex, ShackleRowId);
            if (row == 0) return;

            _paramService.Write(row, AtkParamPcAtkObjOffset, 999);
            _paramService.Write(row, AtkParamPcAppearAiSoundOffset, 0);
            _paramService.Write(row, AtkParamPcHitAiSoundOffset, 0);
            _paramService.Write(row, AtkParamPcAtkBehaviourOffset, 0);
        }

        private void RevertShackleAtkParam()
        {
            var (tableIndex, slotIndex) = ParamIndices.All["AtkParam_Pc"];

            nint row = _paramService.GetParamRow(tableIndex, slotIndex, ShackleRowId);
            if (row == 0) return;

            _paramService.Write(row, AtkParamPcAtkObjOffset, AtkParamPcAtkObjVal);
            _paramService.Write(row, AtkParamPcAppearAiSoundOffset, AtkParamPcAppearAiSoundVal);
            _paramService.Write(row, AtkParamPcHitAiSoundOffset, AtkParamPcHitAiSoundVal);
            _paramService.Write(row, AtkParamPcAtkBehaviourOffset, AtkParamPcAtkBehaviourVal);
        }

        private void PatchUnusedBehaviourParam()
        {
            var (tableIndex, slotIndex) = ParamIndices.All["BehaviorParam_PC"];

            nint row = _paramService.GetParamRow(tableIndex, slotIndex, ModifiedBehaviourRowId);
            if (row == 0) return;

            _paramService.Write(row, ReferenceIdOffset, ShackleRowId);
        }

        private void RevertUnusedBehaviourParam()
        {
            var (tableIndex, slotIndex) = ParamIndices.All["BehaviorParam_PC"];

            nint row = _paramService.GetParamRow(tableIndex, slotIndex, ModifiedBehaviourRowId);
            if (row == 0) return;

            _paramService.Write(row, ReferenceIdOffset, OriginalRowId);
        }


        private void BreakNearbyObjects()
        {
            var playerIns = _playerService.GetPlayerIns();
            if (playerIns == 0) return;

            PatchShackleAtkParam();
            PatchUnusedBehaviourParam();

            _emevdService.ExecuteEmevdCommand(Emevd.EmevdCommands.ShootBullet(10000, 10000, 100,
                ModifiedBehaviourRowId, 0, 1, 0));

            Thread.Sleep(20); // sleep until bullet plays out
            RevertShackleAtkParam();
            RevertUnusedBehaviourParam();
        }
        
        #endregion
    }
}