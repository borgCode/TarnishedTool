using System;
using System.IO;
using System.Text;
using TarnishedTool.Enums;
using TarnishedTool.Interfaces;
using TarnishedTool.Utilities;

namespace TarnishedTool.Memory;

/// <summary>
/// Blocks the game from overwriting save files (*.sl2).
/// The forced save on "Pess Any Button" is redirected to a temp file
/// in %TEMP% so you don't get the "Save Data is corrupted" error. 
/// </summary>
public class SaveGuard(IMemoryService memoryService)
{
    private const int MagicOffset = 0x00;
    private const int EnabledOffset = 0x08;
    private const int RedirectCountOffset = 0x0C;
    private const int OriginalFnOffset = 0x10;
    private const int IatSlotOffset = 0x18;
    private const int SinkPathOffset = 0x20;
    private const int SinkPathMaxBytes = 0x2E0;
    private const int CodeOffset = 0x300;
    private const uint CaveSize = 0x1000;

    private static readonly byte[] Magic = Encoding.ASCII.GetBytes("TTSVGRD1");

    public static string SinkPath => Path.Combine(Path.GetTempPath(), "TarnishedTool_SaveGuard_sink.sl2");

    private int _pid = -1;
    private nint _cave;
    private nint _iatSlot;
    private nint _originalFn;

    public bool IsActive =>
        memoryService.IsAttached && _cave != 0 && _iatSlot != 0 &&
        memoryService.Read<nint>(_iatSlot) == _cave + CodeOffset &&
        memoryService.Read<int>(_cave + EnabledOffset) != 0;

    public int RedirectCount => _cave == 0 ? 0 : memoryService.Read<int>(_cave + RedirectCountOffset);

    public bool Toggle(bool isEnabled)
    {
        if (!memoryService.IsAttached) return false;

        var pid = memoryService.TargetProcess?.Id ?? -1;
        if (pid != _pid)
        {
            _pid = pid;
            _cave = 0;
            _iatSlot = 0;
            _originalFn = 0;
        }

        if (_iatSlot == 0)
        {
            _iatSlot = FindImportSlot("kernel32.dll", "CreateFileW");
            if (_iatSlot == 0) return false;
        }

        var current = memoryService.Read<nint>(_iatSlot);

        if (_cave == 0 && current != 0 && IsOurCave(current - CodeOffset))
        {
            _cave = current - CodeOffset;
            _originalFn = memoryService.Read<nint>(_cave + OriginalFnOffset);
        }

        if (isEnabled)
        {
            if (_cave == 0)
            {
                if (current == 0) return false;
                _cave = memoryService.AllocateMem(CaveSize);
                if (_cave == 0) return false;
                _originalFn = current;

                memoryService.WriteBytes(_cave + CodeOffset, AsmLoader.GetAsmBytes(AsmScript.SaveGuardCreateFileW));
                memoryService.Write(_cave + OriginalFnOffset, _originalFn);
                memoryService.Write(_cave + IatSlotOffset, _iatSlot);
                memoryService.WriteBytes(_cave + MagicOffset, Magic);
            }

            WriteSinkPath();
            memoryService.Write(_cave + EnabledOffset, 1);
            if (memoryService.Read<nint>(_iatSlot) != _cave + CodeOffset)
                WriteSlot(_cave + CodeOffset);

            return IsActive;
        }

        if (_cave != 0)
        {
            memoryService.Write(_cave + EnabledOffset, 0);
            if (memoryService.Read<nint>(_iatSlot) == _cave + CodeOffset && _originalFn != 0)
                WriteSlot(_originalFn);
        }

        TryDeleteSink();
        return true;
    }

    private bool WriteSlot(nint value)
    {
        memoryService.WriteBytesUnprotected(_iatSlot, BitConverter.GetBytes((long)value));
        return memoryService.Read<nint>(_iatSlot) == value;
    }

    private void WriteSinkPath()
    {
        var bytes = Encoding.Unicode.GetBytes(SinkPath + "\0");
        if (bytes.Length > SinkPathMaxBytes)
            throw new PathTooLongException($"Save guard sink path is too long: {SinkPath}");
        memoryService.WriteBytes(_cave + SinkPathOffset, bytes);
    }

    private bool IsOurCave(nint cave)
    {
        var bytes = memoryService.ReadBytes(cave + MagicOffset, Magic.Length);
        for (int i = 0; i < Magic.Length; i++)
            if (bytes[i] != Magic[i])
                return false;
        return true;
    }

    private static void TryDeleteSink()
    {
        try
        {
            if (File.Exists(SinkPath)) File.Delete(SinkPath);
        }
        catch (IOException)
        {
        }
        catch (UnauthorizedAccessException)
        {
        }
    }

    private nint FindImportSlot(string dllName, string functionName)
    {
        var baseAddr = memoryService.BaseAddress;
        if (memoryService.Read<ushort>(baseAddr) != 0x5A4D) return 0; // "MZ"

        var peHeader = baseAddr + memoryService.Read<int>(baseAddr + 0x3C);
        if (memoryService.Read<uint>(peHeader) != 0x4550) return 0; // "PE\0\0"

        var optionalHeader = peHeader + 0x18;
        var importDirRva = memoryService.Read<uint>(optionalHeader + 0x78);
        if (importDirRva == 0) return 0;

        for (var desc = baseAddr + (nint)importDirRva;; desc += 20)
        {
            var originalFirstThunk = memoryService.Read<uint>(desc);
            var nameRva = memoryService.Read<uint>(desc + 12);
            var firstThunk = memoryService.Read<uint>(desc + 16);
            if (nameRva == 0) break;

            if (!ReadAscii(baseAddr + (nint)nameRva, 64).Equals(dllName, StringComparison.OrdinalIgnoreCase))
                continue;
            if (originalFirstThunk == 0) continue;

            for (int i = 0;; i++)
            {
                var thunk = memoryService.Read<ulong>(baseAddr + (nint)originalFirstThunk + i * 8);
                if (thunk == 0) break;
                if ((thunk & 0x8000000000000000UL) != 0) continue; // import by ordinal

                var name = ReadAscii(baseAddr + (nint)(uint)thunk + 2, 128);
                if (name == functionName)
                    return baseAddr + (nint)firstThunk + i * 8;
            }
        }

        return 0;
    }

    private string ReadAscii(nint addr, int maxLength)
    {
        var bytes = memoryService.ReadBytes(addr, maxLength);
        var length = Array.IndexOf(bytes, (byte)0);
        return Encoding.ASCII.GetString(bytes, 0, length < 0 ? bytes.Length : length);
    }
}
