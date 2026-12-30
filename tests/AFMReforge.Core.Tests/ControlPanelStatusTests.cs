using System;
using AFMReforge.Core;

namespace AFMReforge.Core.Tests;

public sealed class ControlPanelStatusTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 30, 0, 0, 0, TimeSpan.Zero);

    [Fact]
    public void Capture_line_follows_the_switch_and_the_gates()
    {
        var state = new RuntimeDiagnosticsState();
        Assert.Equal("꺼짐", ControlPanelStatus.Capture(false, state.Snapshot(), Now));
        Assert.Equal("켜짐 · 게임 대기 중", ControlPanelStatus.Capture(true, state.Snapshot(), Now));

        state.MarkGateFailure(RuntimeGate.PacketCapture, new InvalidOperationException("x"));
        Assert.Equal("오류 · Npcap 설치와 권한을 확인하세요", ControlPanelStatus.Capture(true, state.Snapshot(), Now));
    }

    [Fact]
    public void Alerts_count_as_watching_only_after_a_recent_poll()
    {
        Assert.Equal("감시 중", ControlPanelStatus.Alerts(Now.AddSeconds(-10), Now));
        Assert.Equal("꺼짐 (화면이 닫혔거나 알림이 꺼짐)", ControlPanelStatus.Alerts(Now.AddMinutes(-5), Now));
        Assert.Equal("꺼짐 (화면이 닫혔거나 알림이 꺼짐)", ControlPanelStatus.Alerts(null, Now));
    }
}
