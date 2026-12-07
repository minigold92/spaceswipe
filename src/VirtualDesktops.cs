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
    [DllImport(Dll)] private static extern int MoveWindowToDesktopNumber(IntPtr hwnd, int number);
    [DllImport(Dll)] private static extern int CreateDesktop();
    [DllImport(Dll)] private static extern int RemoveDesktop(int number, int fallback);

    public static int Count => GetDesktopCount();
    public static int Current => GetCurrentDesktopNumber();
    public static int WindowDesktop(IntPtr hwnd) => GetWindowDesktopNumber(hwnd);
    public static bool GoTo(int number) => GoToDesktopNumber(number) >= 0;
    public static bool IsPinned(IntPtr hwnd) => IsPinnedWindow(hwnd) == 1;
    public static bool MoveWindow(IntPtr hwnd, int number) => MoveWindowToDesktopNumber(hwnd, number) >= 0;
    /// <summary>새 데스크톱을 끝에 만들고 번호를 돌려준다 (개발용 시뮬레이션).</summary>
    public static int Create() => CreateDesktop();
    public static bool Remove(int number, int fallback) => RemoveDesktop(number, fallback) >= 0;
}
