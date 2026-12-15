using System;
using System.Collections.Generic;
using System.Linq;
using TarnishedTool.Enums;
using TarnishedTool.Interfaces;
using TarnishedTool.Memory;
using TarnishedTool.Utilities;
using static TarnishedTool.Memory.Offsets;

namespace TarnishedTool.Services
{
    public class EventService(IMemoryService memoryService, HookManager hookManager, IReminderService reminderService) : IEventService
    {
        
        public void SetEvent(long eventId, bool flagValue)
        {
            var bytes = AsmLoader.GetAsmBytes(AsmScript.SetEvent);
            AsmHelper.WriteAbsoluteAddresses(bytes, [
                (memoryService.Read<nint>(VirtualMemFlag.Base), 0x4 + 2 ),
                ((nint) eventId, 0xE + 2),
                (flagValue ? 1 : 0, 0x18 + 2),
                (Functions.SetEvent, 0x22 + 2)
            ]);
            memoryService.AllocateAndExecute(bytes);
        }

        public void SetEvents(IEnumerable<long> eventIds, bool flagValue)
        {
            foreach (var eventId in eventIds)
                SetEvent(eventId, flagValue);
        }

        public bool GetEvent(long flagId)
        {
            var result = CodeCaveOffsets.Base + CodeCaveOffsets.GetEventResult;
            var bytes = AsmLoader.GetAsmBytes(AsmScript.GetEvent);
            AsmHelper.WriteAbsoluteAddresses(bytes, [
                (memoryService.Read<nint>(VirtualMemFlag.Base), 0x0 + 2),
                ((nint) flagId, 0xA + 2),
                (Functions.GetEvent, 0x18 + 2),
                (result, 0x28 + 2)
            ]);

            memoryService.AllocateAndExecute(bytes);
            return memoryService.Read<byte>(result) == 1;
        }

        public bool ReadEvent(long flagId)
        {
            var flagManager = memoryService.Read<nint>(VirtualMemFlag.Base);
            var flagsPerBlock = memoryService.Read<uint>(flagManager + VirtualMemFlag.FlagsPerBlock);
            if (flagsPerBlock == 0) return false;

            var block = GetFlagBlock(flagManager, (uint)flagId / flagsPerBlock);
            if (block == 0) return false;

            var flagIndex = (int)((uint)flagId % flagsPerBlock);
            return memoryService.IsBitSet(block + (flagIndex >> 3), 1 << (7 - (flagIndex & 7)));
        }

        private nint GetFlagBlock(nint flagManager, uint blockId)
        {
            var tree = memoryService.Read<nint>(flagManager + VirtualMemFlag.BlockTree);
            var node = memoryService.Read<nint>(tree + VirtualMemFlag.TreeRoot);
            nint match = 0;

            while (node != 0 && memoryService.Read<byte>(node + VirtualMemFlag.TreeNode.IsNil) == 0)
            {
                if (memoryService.Read<uint>(node + VirtualMemFlag.TreeNode.BlockId) < blockId)
                {
                    node = memoryService.Read<nint>(node + VirtualMemFlag.TreeNode.Right);
                }
                else
                {
                    match = node;
                    node = memoryService.Read<nint>(node + VirtualMemFlag.TreeNode.Left);
                }
            }

            if (match == 0 || memoryService.Read<uint>(match + VirtualMemFlag.TreeNode.BlockId) != blockId) return 0;

            var location = match + VirtualMemFlag.TreeNode.Location;
            return memoryService.Read<int>(match + VirtualMemFlag.TreeNode.LocationType) switch
            {
                1 => memoryService.Read<nint>(flagManager + VirtualMemFlag.Blocks) +
                     memoryService.Read<int>(location) *
                     memoryService.Read<int>(flagManager + VirtualMemFlag.BlockSize),
                2 => memoryService.Read<nint>(location),
                _ => 0
            };
        }

        public void PatchEventEnable()
        {
            memoryService.WriteBytes(Patches.CanDrawEvents1, [0xB0, 0x01]);
            memoryService.WriteBytes(Patches.CanDrawEvents2, [0xB0, 0x01]);
        }

        public void ToggleDrawEvents(bool isEnabled)
        {
            var ptr = memoryService.Read<nint>(CSDbgEvent.Base) + CSDbgEvent.DrawEvent;
            memoryService.Write(ptr, isEnabled);
        }

        public void ToggleDisableEvents(bool isEnabled)
        {
            reminderService.TrySetReminder();
            var ptr = memoryService.Read<nint>(CSDbgEvent.Base) + CSDbgEvent.DisableEvent;
            memoryService.Write(ptr, isEnabled);
        }

        public bool AreAllEventsTrue(long[] eventToCheck) => eventToCheck.All(GetEvent);
        
        public void ToggleEvent(long eventId) => SetEvent(eventId, !GetEvent(eventId));

        public void ToggleEvents(IEnumerable<long> eventIds)
        {
            foreach (var eventId in eventIds)
                SetEvent(eventId, !GetEvent(eventId));
        }
        
        public void ToggleEventLogger(bool isEnabled)
        {
            var code = CodeCaveOffsets.Base + CodeCaveOffsets.EventLogCode;
            if (isEnabled)
            {
                var bytes = AsmLoader.GetAsmBytes(AsmScript.EventLogHook);
                var writeIndex = CodeCaveOffsets.Base + CodeCaveOffsets.EventLogWriteIndex;
                var buffer = CodeCaveOffsets.Base + CodeCaveOffsets.EventLogBuffer;
                var hookLoc = Functions.SetEvent;
                
                AsmHelper.WriteRelativeOffsets(bytes, [
                (code + 0x8, writeIndex, 6, 0x8 + 2),
                (code + 0x13, buffer, 7, 0x13 + 3),
                (code + 0x2B, writeIndex, 6, 0x2B + 2),
                (code + 0x34, hookLoc + 0x5, 5, 0x34 + 1)
                ]);
                
                memoryService.WriteBytes(code, bytes);
                hookManager.InstallHook(code, hookLoc, [0x48, 0x89, 0x5C, 0x24, 0x08]);
            }
            else
            {
                hookManager.UninstallHook(code);
            }
        }
    }
}