// 

using System;
using TarnishedTool.Enums;
using TarnishedTool.Interfaces;
using TarnishedTool.Memory;
using TarnishedTool.Utilities;
using static TarnishedTool.Memory.Offsets;

namespace TarnishedTool.Services;

public class SettingsService(IMemoryService memoryService) : ISettingsService
{
    public void ToggleStutterFix(bool isEnabled) =>
        memoryService.Write(memoryService.Read<nint>(UserInputManager.Base) + UserInputManager.SteamInputEnum,
            isEnabled);

    public void ToggleDisableAchievements(bool isEnabled)
    {
        var isAwardAchievementsEnabledFlag = memoryService.FollowPointers(CSTrophy.Base, [
            CSTrophy.CSTrophyPlatformImp_forSteam,
            CSTrophy.IsAwardAchievementEnabled
        ], false);
        memoryService.Write(isAwardAchievementsEnabledFlag, isEnabled);
    }

    public void ToggleNoLogo(bool isEnabled) =>
        memoryService.WriteBytes(Patches.NoLogo, isEnabled ? [0x90, 0x90] : [0x74, 0x53]);

    private byte? _originalMusicVolume = SettingsManager.Default.HasOriginalMusicVolume
        ? SettingsManager.Default.OriginalMusicVolume
        : null;

    public void ToggleMuteMusic(bool isMuteMusicEnabled)
    {
        var optionsPtr =
            memoryService.Read<nint>(memoryService.Read<nint>(GameDataMan.Base) + GameDataMan.Options);
        var musicPtr = optionsPtr + (int)GameDataMan.OptionsOffsets.Music;

        if (isMuteMusicEnabled)
        {
            if (!SettingsManager.Default.HasOriginalMusicVolume)
            {
                _originalMusicVolume = memoryService.Read<byte>(musicPtr);
                SettingsManager.Default.OriginalMusicVolume = _originalMusicVolume.Value;
                SettingsManager.Default.HasOriginalMusicVolume = true;
                SettingsManager.Default.Save();
            }

            memoryService.Write(musicPtr, (byte)0);
        }
        else
        {
            memoryService.Write(musicPtr, SettingsManager.Default.OriginalMusicVolume);
            SettingsManager.Default.HasOriginalMusicVolume = false;
            SettingsManager.Default.Save();
        }
    }

    public void ToggleMenuDelay(bool isEnabled)
    {
        if (Offsets.Version < GameVersion.Version2_2_0) return;
        
        memoryService.Write(Patches.MenuDelay, isEnabled ? 0f : 0.32f);
    }

    public void ToggleQuitMessage(bool isEnabled) =>
        memoryService.WriteBytes(Patches.NoQuitMessage, isEnabled ? [0x90, 0x90] : [0x74, 0x65]);

    public void ToggleRemoveForcedSave(bool isEnabled)
    {
        if (isEnabled)
        {
            memoryService.WriteBytes(Patches.SavePoll, [0xB8, 0x00, 0x00, 0x00, 0x00]);
            memoryService.WriteBytes(Patches.SaveBeginWrite, [0xB0, 0x01, 0xC3, 0x90]);
        }
        else
        {
            memoryService.WriteBytes(Patches.SaveBeginWrite, [0x80, 0x79, 0x40, 0x00]);
            memoryService.WriteBytes(Patches.SavePoll, [0xB8, 0x04, 0x00, 0x00, 0x00]);
        }
    }
}