using System.Runtime.InteropServices;
using Microsoft.Win32;

namespace CatToolBox.Riserbot.Windows;

/// <summary>
/// Current CPU clock in MHz the way Task Manager computes it: base clock × "% Processor Performance". Needs neither
/// administrator rights nor a driver. The counter is a rate, so the first read (and any failure) is null.
/// </summary>
internal sealed class WinCpuClock : IDisposable
{
    private const uint FormatDouble = 0x00000200, FormatNoCap100 = 0x00008000;
    private nint _query, _counter;
    private int _baseMHz;
    private bool _opened;

    public int? Read()
    {
        if (!_opened)
        {
            _opened = true;
            Open();
            if (_query != 0)
                _ = PdhCollectQueryData(_query);
            return null;
        }
        if (_query == 0 || PdhCollectQueryData(_query) != 0)
            return null;
        if (PdhGetFormattedCounterValue(_counter, FormatDouble | FormatNoCap100, 0, out var v) != 0 || v.Status > 1)
            return null;
        var mhz = _baseMHz * v.Value / 100;
        return mhz is > 0 and < 100_000 ? (int)Math.Round(mhz) : null;
    }

    private void Open()
    {
        using var key = Registry.LocalMachine.OpenSubKey(@"HARDWARE\DESCRIPTION\System\CentralProcessor\0");
        if (key?.GetValue("~MHz") is not int mhz || mhz <= 0)
            return;
        _baseMHz = mhz;
        if (PdhOpenQuery(null, 0, out var query) != 0)
            return;
        if (PdhAddEnglishCounter(query, @"\Processor Information(_Total)\% Processor Performance", 0, out _counter) != 0)
        {
            _ = PdhCloseQuery(query);
            return;
        }
        _query = query;
    }

    public void Dispose()
    {
        if (_query != 0)
            _ = PdhCloseQuery(_query);
        _query = 0;
    }

    [StructLayout(LayoutKind.Explicit, Size = 16)]
    private struct CounterValue
    {
        [FieldOffset(0)] public uint Status;
        [FieldOffset(8)] public double Value;
    }

    [DllImport("pdh.dll", EntryPoint = "PdhOpenQueryW", CharSet = CharSet.Unicode)]
    private static extern int PdhOpenQuery(string? source, nint userData, out nint query);

    [DllImport("pdh.dll", EntryPoint = "PdhAddEnglishCounterW", CharSet = CharSet.Unicode)]
    private static extern int PdhAddEnglishCounter(nint query, string path, nint userData, out nint counter);

    [DllImport("pdh.dll")]
    private static extern int PdhCollectQueryData(nint query);

    [DllImport("pdh.dll")]
    private static extern int PdhGetFormattedCounterValue(nint counter, uint format, nint type, out CounterValue value);

    [DllImport("pdh.dll")]
    private static extern int PdhCloseQuery(nint query);
}
