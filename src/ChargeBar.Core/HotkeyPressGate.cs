namespace ChargeBar.Core;

/// <summary>
/// Turns raw hotkey notifications into one toggle per physical press.
/// A second WM_HOTKEY, key-repeat, or a duplicate registration while the key
/// is still down is ignored. The next press is accepted after the key is released.
/// </summary>
public sealed class HotkeyPressGate
{
    public const int RepeatGuardMs = 40;
    public const int StuckPressMs = 1500;

    private bool _waitingForRelease;
    private long _acceptedAtMs;
    private bool _hasAccepted;

    public bool WaitingForRelease => _waitingForRelease;

    public bool TryAcceptPress(long nowMs, bool keyCurrentlyDown)
    {
        if (_waitingForRelease)
        {
            var heldTooLong = _hasAccepted && nowMs - _acceptedAtMs >= StuckPressMs;
            if (keyCurrentlyDown && !heldTooLong)
                return false;
            _waitingForRelease = false;
            if (!keyCurrentlyDown)
                return false;
        }

        if (_hasAccepted && nowMs - _acceptedAtMs < RepeatGuardMs)
            return false;

        _waitingForRelease = true;
        _acceptedAtMs = nowMs;
        _hasAccepted = true;
        return true;
    }

    public void NotifyKeyReleased()
    {
        _waitingForRelease = false;
    }
}
