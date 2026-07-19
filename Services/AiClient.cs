using System.Diagnostics;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace ExacodePowerToys.Services;

public record Suggestions(string Grammar, string Technical, string Natural)
{
    public string this[string key] => key switch
    {
        "grammar" => Grammar,
        "technical" => Technical,
        "natural" => Natural,
        _ => "",
    };
}

/// <summary>Calls the OpenAI-compatible endpoint; asks for three rewrites in one request.</summary>
public class AiClient
{
    private const string SystemPrompt = """
You are a writing assistant for a non-native English speaker working in a professional
software/engineering environment.

The user's selected text may be written in English OR in another language (most often
Vietnamese). Produce THREE English versions and return them as a single JSON object with
exactly these keys:
- "grammar":  If the text is English, fix only grammar, spelling and punctuation, keeping the
              original wording and meaning as close as possible. If the text is NOT English,
              translate it into English faithfully, staying close to the original meaning.
- "technical": An English version in a precise, professional, technical tone suitable for engineering documentation.
- "natural":  An English version that sounds like a fluent native English speaker would naturally say it.

Rules:
- Every value MUST be written in English, even when the input is not.
- Return ONLY the JSON object. No markdown, no code fences, no explanation.
- Preserve the original intent; do not add new facts.
""";

    // Display order + the default (English-input) labels. The row-1 label adapts to the
    // input language at display time — see LabelFor / LooksNonEnglish.
    public static readonly (string Key, string Label)[] VariantOrder =
    {
        ("grammar", "Correct grammar"),
        ("technical", "More technical"),
        ("natural", "More natural"),
    };

    /// <summary>The popup/balloon label for a variant. Row 1 becomes "Translation" for non-English input.</summary>
    public static string LabelFor(string key, bool translate) => key switch
    {
        "grammar" => translate ? "Translation" : "Correct grammar",
        "technical" => "More technical",
        "natural" => "More natural",
        _ => key,
    };

    /// <summary>
    /// Rough guess used only to pick the row-1 label: does the input look non-English (e.g.
    /// Vietnamese)? Vietnamese typed with diacritics — the normal case — has many non-ASCII
    /// letters; plain-ASCII text is treated as English. The AI does the real rewrite-or-
    /// translate decision itself, so a wrong guess here only mislabels one row, never the output.
    /// </summary>
    public static bool LooksNonEnglish(string? text)
    {
        if (string.IsNullOrEmpty(text)) return false;
        int letters = 0, nonAscii = 0;
        foreach (var ch in text)
            if (char.IsLetter(ch)) { letters++; if (ch > 0x7F) nonAscii++; }
        return letters > 0 && nonAscii * 100 / letters >= 15;  // ≥15% accented letters → translate
    }

    private static HttpClient BuildClient(AppConfig cfg)
    {
        var client = new HttpClient { Timeout = TimeSpan.FromSeconds(30) };
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", cfg.ApiKey);
        foreach (var (k, v) in cfg.Headers)
            client.DefaultRequestHeaders.TryAddWithoutValidation(k, v);
        return client;
    }

    private static StringContent Body(AppConfig cfg, string userText, int maxTokens, double temperature)
    {
        var payload = new
        {
            model = cfg.Model,
            messages = new object[]
            {
                new { role = "system", content = SystemPrompt },
                new { role = "user", content = userText },
            },
            max_tokens = maxTokens,
            temperature,
        };
        return new StringContent(JsonSerializer.Serialize(payload), Encoding.UTF8, "application/json");
    }

    /// <summary>The magic key "demo" runs fully offline with mock rewrites (for testing).</summary>
    public static bool IsDemoKey(AppConfig cfg) =>
        string.Equals(cfg.ApiKey?.Trim(), "demo", StringComparison.OrdinalIgnoreCase);

    public async Task<Suggestions> GetSuggestionsAsync(string text, AppConfig cfg)
    {
        if (IsDemoKey(cfg))
        {
            await Task.Delay(450);  // simulate latency so the popup's "Thinking…" shows
            return MockRewriter.Rewrite(text);
        }

        using var client = BuildClient(cfg);
        using var resp = await client.PostAsync(
            $"{cfg.BaseUrl.TrimEnd('/')}/chat/completions",
            Body(cfg, text, cfg.MaxTokens, cfg.Temperature));
        resp.EnsureSuccessStatusCode();

        var json = await resp.Content.ReadAsStringAsync();
        var content = JsonDocument.Parse(json)
            .RootElement.GetProperty("choices")[0]
            .GetProperty("message").GetProperty("content").GetString() ?? "";
        return Parse(content);
    }

    public async Task<(bool ok, string message)> TestConnectionAsync(AppConfig cfg)
    {
        if (IsDemoKey(cfg))
        {
            await Task.Delay(200);
            return (true, "Demo mode — no live API call");
        }

        var sw = Stopwatch.StartNew();
        try
        {
            using var client = BuildClient(cfg);
            using var resp = await client.PostAsync(
                $"{cfg.BaseUrl.TrimEnd('/')}/chat/completions",
                Body(cfg, "ping", 1, 0));
            resp.EnsureSuccessStatusCode();
            return (true, $"Success · replied in {sw.Elapsed.TotalSeconds:0.0}s");
        }
        catch (Exception ex)
        {
            return (false, ex.Message);
        }
    }

    private static Suggestions Parse(string content)
    {
        content = content.Trim();
        content = Regex.Replace(content, "^```(?:json)?", "").Trim();
        content = Regex.Replace(content, "```$", "").Trim();
        try
        {
            var doc = JsonDocument.Parse(content).RootElement;
            return new Suggestions(Str(doc, "grammar"), Str(doc, "technical"), Str(doc, "natural"));
        }
        catch (JsonException)
        {
            var m = Regex.Match(content, "\\{.*\\}", RegexOptions.Singleline);
            if (m.Success)
            {
                try
                {
                    var doc = JsonDocument.Parse(m.Value).RootElement;
                    return new Suggestions(Str(doc, "grammar"), Str(doc, "technical"), Str(doc, "natural"));
                }
                catch (JsonException) { }
            }
            return new Suggestions(content, "", "");  // fallback: show raw text
        }
    }

    private static string Str(JsonElement obj, string key) =>
        obj.TryGetProperty(key, out var v) ? (v.GetString() ?? "").Trim() : "";
}

/// <summary>Offline mock used by demo mode — produces three distinct-looking rewrites.</summary>
public static class MockRewriter
{
    public static Suggestions Rewrite(string text)
    {
        var g = Grammar(text);
        var technical = "Please be advised: " + LowerFirst(g);
        var natural = "Hey, just a heads-up — " + LowerFirst(g);
        return new Suggestions(g, technical, natural);
    }

    private static string Grammar(string t)
    {
        t = t.Trim();
        if (t.Length == 0) return "(nothing selected)";
        t = Regex.Replace(t, "\\bi\\b", "I");            // standalone "i" -> "I"
        t = char.ToUpper(t[0]) + t[1..];                  // capitalize first letter
        if (!".!?".Contains(t[^1])) t += ".";             // ensure end punctuation
        return t;
    }

    private static string LowerFirst(string s) =>
        string.IsNullOrEmpty(s) ? s : char.ToLower(s[0]) + s[1..];
}
