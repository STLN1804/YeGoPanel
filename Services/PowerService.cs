using System.Runtime.InteropServices;

namespace YeGoPanel.Services;

/// <summary>Keeps the classroom display awake while YeGoPanel is running.</summary>
public static class PowerService
{
    private const uint ES_CONTINUOUS = 0x80000000;
    private const uint ES_SYSTEM_REQUIRED = 0x00000001;
    private const uint ES_DISPLAY_REQUIRED = 0x00000002;

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern uint SetThreadExecutionState(uint esFlags);

    public static void Enable()
    {
        try { SetThreadExecutionState(ES_CONTINUOUS | ES_SYSTEM_REQUIRED | ES_DISPLAY_REQUIRED); }
        catch { /* best effort */ }
    }

    public static void Disable()
    {
        try { SetThreadExecutionState(ES_CONTINUOUS); }
        catch { /* best effort */ }
    }
}
