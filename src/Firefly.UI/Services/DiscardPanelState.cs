namespace Firefly.UI.Services;

/// <summary>
/// Right-edge discard drawer. Buy auto-opens it and closes it when Buy ends.
/// A player-opened browse stays until they close it. Map picks and pending
/// choices do not close the drawer on their own.
/// </summary>
public sealed class DiscardPanelState
{
    public bool IsOpen { get; private set; }
    public string? FocusTarget { get; private set; }

    /// <summary>
    /// True when the drawer was opened by the Buy flow (start Buy or Inspect discards).
    /// Manual Discards browse leaves this false so Buy ending does not slam it shut.
    /// </summary>
    public bool OpenedForBuy { get; private set; }

    public void OpenManual(string? focusTarget = null)
    {
        IsOpen = true;
        FocusTarget = focusTarget;
        OpenedForBuy = false;
    }

    public void OpenForBuy(string? focusTarget = null)
    {
        IsOpen = true;
        FocusTarget = focusTarget;
        OpenedForBuy = true;
    }

    /// <summary>Player used the Discards tab or the panel close button.</summary>
    public void UserSetOpen(bool open)
    {
        IsOpen = open;
        if (!open)
        {
            FocusTarget = null;
            OpenedForBuy = false;
            return;
        }

        // Tab browse is independent of Buy, even if Buy chrome is still up.
        OpenedForBuy = false;
    }

    public void FocusConsumed() => FocusTarget = null;

    /// <summary>
    /// Buy finished or was cancelled. Closes only a Buy-opened drawer.
    /// </summary>
    public void OnBuyEnded()
    {
        if (!OpenedForBuy)
            return;

        IsOpen = false;
        FocusTarget = null;
        OpenedForBuy = false;
    }

    /// <summary>
    /// A map pick or pending choice started while Buy is still in progress.
    /// Leave the drawer as the player left it.
    /// </summary>
    public void OnPendingOrMapPickStarted()
    {
    }

    public void Close()
    {
        IsOpen = false;
        FocusTarget = null;
        OpenedForBuy = false;
    }
}
