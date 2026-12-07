namespace SpaceSwipe;

/// <summary>손가락 하나. X, Y는 터치패드 기준 0~1 (오른쪽, 아래가 +).</summary>
public readonly record struct Contact(int Id, double X, double Y, bool Tip);

/// <summary>한 순간의 터치패드 상태.</summary>
public sealed record TouchFrame(Contact[] Contacts, double TimeMs)
{
    public int TipCount => Contacts.Count(c => c.Tip);
}

/// <summary>
/// 정밀 터치패드(PTP)는 손가락을 한 보고서에 다 담거나(병렬), 여러 보고서에 나눠 보낸다(하이브리드).
/// 하이브리드에서는 첫 보고서의 Contact Count가 전체 손가락 수이고, 이어지는 보고서는 0이다.
/// 이 클래스는 보고서 단위 입력을 받아 손가락이 다 모이면 프레임 하나로 내보낸다.
/// </summary>
public sealed class FrameAssembler
{
    private readonly List<Contact> _pending = new();
    private int _expected;

    /// <param name="contactCount">보고서의 Contact Count 값. 장치에 없으면 -1.</param>
    /// <param name="slots">보고서에 든 손가락 슬롯들 (장치의 손가락 컬렉션 순서대로)</param>
    /// <returns>완성된 프레임 또는 null</returns>
    public TouchFrame? Add(int contactCount, IReadOnlyList<Contact> slots, double timeMs)
    {
        if (contactCount < 0)
            return new TouchFrame(slots.ToArray(), timeMs);   // 개수 정보가 없으면 보고서 하나가 곧 프레임
        if (contactCount > 0) {
            _pending.Clear();
            _expected = contactCount;
        }
        if (_expected == 0)
            return null;                                      // 시작 보고서 없이 이어지는 보고서: 버림
        foreach (var c in slots) {
            if (_pending.Count >= _expected)
                break;
            _pending.Add(c);
        }
        if (_pending.Count < _expected)
            return null;
        var frame = new TouchFrame(_pending.ToArray(), timeMs);
        _pending.Clear();
        _expected = 0;
        return frame;
    }
}
