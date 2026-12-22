using System;

namespace GuildWarsCompanion.Blish;

/// <summary>What the card's SKIP says.</summary>
public enum SkipState
{
    Ready,

    /// <summary>Pressed, and the phone is choosing.</summary>
    Asked,

    /// <summary>Pressed, and nothing came back.</summary>
    Unanswered
}

/// <summary>
/// The card's SKIP, less its drawing, so the tests can compile it.
///
/// The phone chooses what comes next, and it only listens while its map or compass is open. A
/// press nobody heard has to say so, or the button looks broken.
/// </summary>
public sealed class SkipButton
{
    /// <summary>How long the phone gets to answer.</summary>
    public static readonly TimeSpan Patience = TimeSpan.FromSeconds(6);

    /// <summary>How long the card then says that it did not.</summary>
    public static readonly TimeSpan Complaint = TimeSpan.FromSeconds(5);

    private DateTime? _pressed;

    /// <summary>Whether this press counts: a second one before the answer would skip two.</summary>
    public bool Press(DateTime now)
    {
        if (At(now) == SkipState.Asked) return false;

        _pressed = now;

        return true;
    }

    /// <summary>Another objective has arrived.</summary>
    public void Answered() => _pressed = null;

    public SkipState At(DateTime now)
    {
        if (_pressed is not { } pressed || now - pressed >= Patience + Complaint) return SkipState.Ready;

        return now - pressed < Patience ? SkipState.Asked : SkipState.Unanswered;
    }
}
