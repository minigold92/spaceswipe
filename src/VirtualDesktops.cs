using System.Runtime.InteropServices;

namespace SpaceSwipe;

/// <summary>VirtualDesktopAccessor.dll (Ciantic, MIT) 래퍼. 오류 시 -1을 돌려준다.</summary>
internal static class VirtualDesktops
{
    private const string Dll = "VirtualDesktopAccessor.dll";

    [DllImport(Dll)] private static extern int GetDesktopCount();
    [DllImport(Dll)] private static extern int GetCurrentDesktopNumber();
    [DllImport(Dll)] private static extern int GetWindowDesktopNumber(IntPtr hwnd);
    [DllImport(Dll)] private static extern int GoToDesktopNumber(int number);
    [DllImport(Dll)] private static extern int IsPinnedWindow(IntPtr hwnd);

    public static int Count => GetDesktopCount();
    public static int Current => GetCurrentDesktopNumber();
    public static int WindowDesktop(IntPtr hwnd) => GetWindowDesktopNumber(hwnd);
    public static bool GoTo(int number) => GoToDesktopNumber(number) >= 0;
    public static bool IsPinned(IntPtr hwnd) => IsPinnedWindow(hwnd) == 1;
}
