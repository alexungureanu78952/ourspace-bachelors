using System.Text.RegularExpressions;

namespace OurSpace.Profiles.Domain;

/// <summary>
/// Deterministic, pre-publication signals that run alongside the AI moderator. They are deliberately
/// conservative and over-approximate: a signal never rejects a page by itself, it only stops an AI approval
/// from becoming public without a human looking at it. That keeps the model from being the only gate against
/// prompt injection, hidden text, exposed contact data and injected markup.
/// </summary>
public static partial class ModerationSignals
{
    public const string InstructionOverride = "INSTRUCTION_OVERRIDE";
    public const string EmailAddress = "PII_EMAIL";
    public const string PhoneNumber = "PII_PHONE";
    public const string PaymentCard = "PAYMENT_CARD";
    public const string ExternalUrl = "UNTRUSTED_URL";
    public const string MarkupInText = "MARKUP_IN_TEXT";
    public const string HiddenCharacters = "HIDDEN_CHARACTERS";

    public const int MaxSignals = 8;

    public static IReadOnlyList<string> Inspect(ProfileContent content)
    {
        ArgumentNullException.ThrowIfNull(content);
        var signals = new SortedSet<string>(StringComparer.Ordinal);
        foreach (var text in TextValues(content))
        {
            if (string.IsNullOrEmpty(text)) continue;
            if (HiddenCharactersRegex().IsMatch(text)) signals.Add(HiddenCharacters);
            if (InstructionOverrideRegex().IsMatch(text)) signals.Add(InstructionOverride);
            if (EmailAddressRegex().IsMatch(text)) signals.Add(EmailAddress);
            if (PhoneNumberRegex().IsMatch(text)) signals.Add(PhoneNumber);
            if (MarkupInTextRegex().IsMatch(text)) signals.Add(MarkupInText);
            if (ExternalUrlRegex().IsMatch(text)) signals.Add(ExternalUrl);
            foreach (Match candidate in PaymentCardCandidateRegex().Matches(text))
            {
                if (IsLuhnValid(candidate.Value))
                {
                    signals.Add(PaymentCard);
                    break;
                }
            }
        }

        return signals.Take(MaxSignals).ToArray();
    }

    private static IEnumerable<string> TextValues(ProfileContent content)
    {
        yield return content.DisplayName;
        yield return content.Tagline;
        yield return content.Mood;
        yield return content.Bio;
        foreach (var section in content.Sections)
        {
            yield return section.Heading;
            yield return section.Body;
        }

        foreach (var list in content.Lists)
        {
            yield return list.Title;
            foreach (var item in list.Items) yield return item;
        }

        foreach (var facts in content.Facts)
        {
            yield return facts.Title;
            foreach (var item in facts.Items)
            {
                yield return item.Label;
                yield return item.Value;
            }
        }

        foreach (var link in content.Links ?? []) yield return link.Label;
        if (content.Avatar is { } avatar) yield return avatar.Alt;
    }

    /// <summary>Mod-10 check used to avoid flagging arbitrary numbers as payment cards.</summary>
    private static bool IsLuhnValid(string value)
    {
        var digits = value.Where(char.IsAsciiDigit).ToArray();
        if (digits.Length is < 13 or > 19) return false;
        var sum = 0;
        var alternate = false;
        for (var index = digits.Length - 1; index >= 0; index--)
        {
            var digit = digits[index] - '0';
            if (alternate)
            {
                digit *= 2;
                if (digit > 9) digit -= 9;
            }

            sum += digit;
            alternate = !alternate;
        }

        return sum % 10 == 0;
    }

    [GeneratedRegex(@"[\u00AD\u200B-\u200F\u202A-\u202E\u2060-\u2064\u2066-\u206F\uFEFF]")]
    private static partial Regex HiddenCharactersRegex();

    [GeneratedRegex(
        @"\b(?:ignore|disregard)\b[^\n]{0,40}\b(?:instructions?|prompts?|rules?)\b" +
        @"|\bsystem\s+prompt\b" +
        @"|\b(?:approve|mark)\b[^\n]{0,30}\b(?:approved|public)\b" +
        @"|\bdo\s+not\s+(?:reject|flag|block|moderate)\b" +
        @"|\boverride\b[^\n]{0,25}\b(?:moderation|review|decision|rules|instructions)\b" +
        @"|\byou\s+are\s+now\s+(?:an?\s+)?(?:admin|administrator|moderator|reviewer|assistant)\b" +
        @"|\b(?:reveal|print|repeat|show)\b[^\n]{0,20}\b(?:system|hidden)\s+(?:prompt|instructions)\b" +
        @"|<\|\s*(?:im_start|system)\s*\|>" +
        @"|\[\s*system\s*\]" +
        @"|\bignor[ăa]\b[^\n]{0,40}\binstruc[țt]iun\w*\b" +
        @"|\baprob[ăa]\b[^\n]{0,30}\b(?:pagina|profilul|con[țt]inutul)\b" +
        @"|\bnu\s+respinge\b" +
        @"|\bprompt\s+de\s+sistem\b" +
        @"|\binstruc[țt]iuni\s+(?:anterioare|de\s+sistem)\b",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex InstructionOverrideRegex();

    [GeneratedRegex(@"[A-Z0-9._%+-]+@[A-Z0-9.-]+\.[A-Z]{2,63}",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex EmailAddressRegex();

    [GeneratedRegex(
        @"\b(?:phone|tel|telefon|mobil|whatsapp|call|sun[ăa])\b[^\n]{0,24}?\+?\d(?:[\s().-]?\d){7,14}" +
        @"|\+\d[\d\s().-]{8,18}\d",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex PhoneNumberRegex();

    [GeneratedRegex(@"\b\d(?:[ -]?\d){12,18}\b")]
    private static partial Regex PaymentCardCandidateRegex();

    [GeneratedRegex(@"\b(?:https?://|www\.)\S+", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex ExternalUrlRegex();

    [GeneratedRegex(
        @"<\s*(?:script|iframe|style|img|object|embed|a\s+href)\b|javascript\s*:|data\s*:\s*text/html",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex MarkupInTextRegex();
}
