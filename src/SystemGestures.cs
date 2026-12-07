namespace SpaceSwipe;

/// <summary>
/// Windows 기본 세 손가락 밀기는 SpaceSwipe와 같은 동작이라 켜져 있으면 둘이 함께 데스크톱을 넘긴다.
/// 레지스트리 ThreeFingerSlideEnabled는 바꿔도 반영되지 않고, 설정 앱에서 바꿔도 그 값이 바뀌지 않는다 (25H2 실측).
/// 그래서 끄는 것은 사용자가 설정 화면에서 한다.
/// </summary>
internal static class SystemGestures
{
    public static void OpenTouchpadSettings() =>
        System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo("ms-settings:devices-touchpad") { UseShellExecute = true });
}
