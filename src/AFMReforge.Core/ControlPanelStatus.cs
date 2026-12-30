namespace AFMReforge.Core;

/// <summary>The status lines shown in the program window.</summary>
public static class ControlPanelStatus
{
    /// <summary>The screen asks for alerts every few seconds while it is open with alerts on.</summary>
    public static readonly TimeSpan AlertPollGrace = TimeSpan.FromSeconds(90);

    public static string Capture(bool enabled, RuntimeDiagnosticsSnapshot snapshot, DateTimeOffset now)
    {
        ArgumentNullException.ThrowIfNull(snapshot);
        if (!enabled)
            return "꺼짐";

        bool Is(RuntimeGate gate, string status) => snapshot.Gates.Any(x => x.Gate == gate && x.Status == status);

        if (Is(RuntimeGate.AfmCore, "FAIL") || Is(RuntimeGate.PacketCapture, "FAIL"))
            return "오류 · Npcap 설치와 권한을 확인하세요";
        if (snapshot.LastResponseTime is { } at)
            return $"켜짐 · 마지막 시장 조회 {Ago(now - at)}";
        return Is(RuntimeGate.PacketCapture, "PASS")
            ? "켜짐 · 게임 연결 확인, 시장 조회 대기"
            : "켜짐 · 게임 대기 중";
    }

    public static string Alerts(DateTimeOffset? lastPoll, DateTimeOffset now)
        => lastPoll is { } at && now - at <= AlertPollGrace
            ? "감시 중"
            : "꺼짐 (화면이 닫혔거나 알림이 꺼짐)";

    private static string Ago(TimeSpan age)
        => age < TimeSpan.FromMinutes(1) ? "방금"
            : age < TimeSpan.FromHours(1) ? $"{(int)age.TotalMinutes}분 전"
            : $"{(int)age.TotalHours}시간 전";
}
