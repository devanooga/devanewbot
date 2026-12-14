namespace devanewbot.Services;

public class ModerationOptions
{
    public string? AnnounceChannelId { get; set; }

    // GitHub's contents API rather than raw.githubusercontent.com, which serves a merged change up to five minutes late.
    public string ListUrl { get; set; } =
        "https://api.github.com/repos/devanooga/devanooga-meta/contents/administration/administrative-actions.md";

    public bool AnnounceConfigured => !string.IsNullOrWhiteSpace(AnnounceChannelId) && !AnnounceChannelId.StartsWith("#{");
}
