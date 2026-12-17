using System.Text;
using System.Text.RegularExpressions;

namespace Hearly.Voice;

/// <summary>Prepares written answer text for speech: drops code blocks and markdown, splits into sentences.</summary>
public static partial class SpokenText
{
    public const int MaxSentenceChars = 300;

    [GeneratedRegex(@"```.*?(```|$)", RegexOptions.Singleline)] private static partial Regex CodeBlock();
    [GeneratedRegex(@"`([^`]*)`")] private static partial Regex InlineCode();
    [GeneratedRegex(@"\[([^\]]+)\]\([^)]+\)")] private static partial Regex Link();
    [GeneratedRegex(@"^\s{0,3}(#{1,6}|[-*+]|\d+[.)]|>)\s+", RegexOptions.Multiline)] private static partial Regex LinePrefix();
    [GeneratedRegex(@"[*_~#|]+")] private static partial Regex Emphasis();
    [GeneratedRegex(@"(?<=[.!?।])\s+|\n+")] private static partial Regex SentenceBreak();
    [GeneratedRegex(@"\s+")] private static partial Regex Spaces();
    [GeneratedRegex(@"[ऀ-ॿ]")] private static partial Regex Devanagari();
    [GeneratedRegex(@"\b(hai|hain|nahi|nahin|kya|karo|karna|kaise|yeh|woh|toh|aur|mein|ka|ki|ke|ko|se|ho|tha|thi|kar|raha|rahi|hota|hoti|wala|wali|dekho|samjho|matlab|isliye|agar|lekin|bhi)\b", RegexOptions.IgnoreCase)]
    private static partial Regex HinglishWord();

    /// <summary>Sentences to speak, in order. Code is not read aloud.</summary>
    public static IReadOnlyList<string> Sentences(string text)
    {
        if (string.IsNullOrWhiteSpace(text)) return [];
        var plain = CodeBlock().Replace(text, "\n");
        plain = InlineCode().Replace(plain, "$1");
        plain = Link().Replace(plain, "$1");
        plain = LinePrefix().Replace(plain, "");
        plain = Emphasis().Replace(plain, "");
        var result = new List<string>();
        foreach (var part in SentenceBreak().Split(plain))
        {
            var sentence = Spaces().Replace(part, " ").Trim();
            if (sentence.Length == 0 || !sentence.Any(char.IsLetterOrDigit)) continue;
            result.AddRange(Chunk(sentence));
        }
        return result;
    }

    /// <summary>Devanagari, or romanised text with several common Hindi words, is spoken as Hindi.</summary>
    public static VoiceLanguage LanguageOf(string text)
    {
        if (Devanagari().IsMatch(text)) return VoiceLanguage.Hindi;
        int words = Spaces().Split(text.Trim()).Length;
        int hindi = HinglishWord().Matches(text).Count;
        return words > 0 && hindi >= 2 && hindi * 5 >= words ? VoiceLanguage.Hindi : VoiceLanguage.English;
    }

    private static IEnumerable<string> Chunk(string sentence)
    {
        if (sentence.Length <= MaxSentenceChars) { yield return sentence; yield break; }
        var current = new StringBuilder();
        foreach (var word in sentence.Split(' '))
        {
            if (current.Length > 0 && current.Length + word.Length + 1 > MaxSentenceChars)
            {
                yield return current.ToString();
                current.Clear();
            }
            if (current.Length > 0) current.Append(' ');
            current.Append(word);
        }
        if (current.Length > 0) yield return current.ToString();
    }
}
