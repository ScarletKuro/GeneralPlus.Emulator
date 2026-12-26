// SPDX-License-Identifier: GPL-2.0-or-later
namespace GeneralPlus.Hosting;

// Linking the device with another player's.
public sealed partial class EmulatorClient
{
    // Counts the links started and ended, to recognize an answer that comes too late.
    private int _linkAttempt;

    /// <summary>The ways this host can link the open device; none without a link or a game.</summary>
    public LinkMethods LinkMethods => Controls?.Link is { } link ? _host.LinkMethodsFor(link) : LinkMethods.None;

    /// <summary>Whether this host can link the open device at all.</summary>
    public bool CanLink => LinkMethods != LinkMethods.None;

    /// <summary>The device link's current state.</summary>
    public LinkStatus Link { get; private set; } = LinkStatus.Off;

    /// <summary>What to do in the game once the devices are linked.</summary>
    public string LinkedAdvice => Controls?.Definition.Help.Linked is { Length: > 0 } advice
        ? advice : "Start the game's own link on both devices.";

    /// <summary>The invite code to send to the other player, while this one waits for their reply.</summary>
    public string? InviteCode { get; private set; }

    /// <summary>The reply code to send back to the player who invited this one, until the link opens.</summary>
    public string? ReplyCode { get; private set; }

    /// <summary>Host a link with a device nearby, join one, or end any link.</summary>
    public async Task LinkAsync(LinkMode mode)
    {
        RequireLink();
        ClearCodes();
        int attempt = ++_linkAttempt;
        LinkStatus status = await _host.LinkAsync(mode);
        if (attempt == _linkAttempt)
        {
            Link = status;
            Changed?.Invoke();
        }
    }

    /// <summary>Starts a link over the internet; <see cref="InviteCode"/> is for the other player.</summary>
    public async Task InviteAsync()
    {
        if (await StartInternetLinkAsync(_host.InviteAsync) is { } code)
        {
            InviteCode = code;
            ForgetUnusedCodes();
            Changed?.Invoke();
        }
    }

    /// <summary>Joins a link over the internet; <see cref="ReplyCode"/> is for the player who invited.</summary>
    public async Task AnswerInviteAsync(string invite)
    {
        if (await StartInternetLinkAsync(() => _host.AnswerInviteAsync(invite)) is { } code)
        {
            ReplyCode = code;
            ForgetUnusedCodes();
            Changed?.Invoke();
        }
    }

    /// <summary>Opens the link this player invited to, with the other's reply code.</summary>
    public async Task AcceptReplyAsync(string reply)
    {
        RequireLink();
        int attempt = _linkAttempt;
        try
        {
            await _host.AcceptReplyAsync(reply);
            if (attempt == _linkAttempt)
            {
                // The host takes one reply for an invite; from here on the two only look for each other.
                InviteCode = null;
                Changed?.Invoke();
            }
        }
        catch (EmulatorHostException) when (attempt != _linkAttempt)
        {
            // The player ended this link meanwhile.
        }
    }

    void IEmulatorEvents.OnLinkStatus(LinkStatus status)
    {
        Link = status;
        ForgetUnusedCodes();
        Changed?.Invoke();
    }

    // The code for the other player, or null when the player has ended or replaced this link meanwhile.
    private async Task<string?> StartInternetLinkAsync(Func<Task<string>> start)
    {
        RequireLink();
        ClearCodes();
        int attempt = ++_linkAttempt;
        try
        {
            string code = await start();
            return attempt == _linkAttempt ? code : null;
        }
        catch (EmulatorHostException) when (attempt != _linkAttempt)
        {
            return null;
        }
    }

    private void RequireLink()
    {
        if (Controls?.Link is null)
        {
            throw new EmulatorHostException("This device cannot link.");
        }
    }

    // A code works once: neither a link that opened nor one that ended needs it any more.
    private void ForgetUnusedCodes()
    {
        if (Link.State is not (LinkState.Hosting or LinkState.Searching))
        {
            ClearCodes();
        }
    }

    private void ClearCodes()
    {
        InviteCode = null;
        ReplyCode = null;
    }
}
