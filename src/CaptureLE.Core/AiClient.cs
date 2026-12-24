using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace CaptureLE.Core;

public enum AiProvider { Anthropic, OpenAI, Gemini }

public sealed class AiException(string message) : Exception(message);

/// <summary>Appelle l'API du fournisseur choisi avec la clé du client : un texte, des images en JPEG, une réponse en JSON.</summary>
public sealed class AiClient(HttpClient http, AiProvider provider, string apiKey, string model)
{
    public static string DefaultModel(AiProvider p) => p switch
    {
        AiProvider.Anthropic => "claude-sonnet-5-5",
        AiProvider.OpenAI => "gpt-4o",
        _ => "gemini-2.5-flash",
    };

    public static string ProviderName(AiProvider p) => p switch { AiProvider.Anthropic => "Anthropic (Claude)", AiProvider.OpenAI => "OpenAI", _ => "Google (Gemini)" };

    public async Task<string> CompleteJsonAsync(string prompt, IReadOnlyList<byte[]> jpegs, CancellationToken ct = default)
    {
        using var req = BuildRequest(prompt, jpegs);
        HttpResponseMessage res;
        try { res = await http.SendAsync(req, ct); }
        catch (HttpRequestException e) { throw new AiException("Connexion impossible : " + e.Message); }
        using (res)
        {
            string body = await res.Content.ReadAsStringAsync(ct);
            if (!res.IsSuccessStatusCode) throw new AiException($"{ProviderName(provider)} a refusé la demande ({(int)res.StatusCode}) : {ErrorMessage(body)}");
            return ExtractText(provider, body);
        }
    }

    public HttpRequestMessage BuildRequest(string prompt, IReadOnlyList<byte[]> jpegs)
    {
        var b64 = jpegs.Select(Convert.ToBase64String).ToList();
        HttpRequestMessage req;
        switch (provider)
        {
            case AiProvider.Anthropic:
                req = Post("https://api.anthropic.com/v1/messages", new JsonObject
                {
                    ["model"] = model,
                    ["max_tokens"] = 4096,
                    ["messages"] = new JsonArray(new JsonObject
                    {
                        ["role"] = "user",
                        ["content"] = new JsonArray([.. b64.Select(d => (JsonNode)new JsonObject
                        {
                            ["type"] = "image",
                            ["source"] = new JsonObject { ["type"] = "base64", ["media_type"] = "image/jpeg", ["data"] = d },
                        }), new JsonObject { ["type"] = "text", ["text"] = prompt }]),
                    }),
                });
                req.Headers.Add("x-api-key", apiKey);
                req.Headers.Add("anthropic-version", "2023-06-01");
                break;
            case AiProvider.OpenAI:
                req = Post("https://api.openai.com/v1/chat/completions", new JsonObject
                {
                    ["model"] = model,
                    ["response_format"] = new JsonObject { ["type"] = "json_object" },
                    ["messages"] = new JsonArray(new JsonObject
                    {
                        ["role"] = "user",
                        ["content"] = new JsonArray([new JsonObject { ["type"] = "text", ["text"] = prompt }, .. b64.Select(d => (JsonNode)new JsonObject
                        {
                            ["type"] = "image_url",
                            ["image_url"] = new JsonObject { ["url"] = "data:image/jpeg;base64," + d },
                        })]),
                    }),
                });
                req.Headers.Authorization = new AuthenticationHeaderValue("Bearer", apiKey);
                break;
            default:
                req = Post($"https://generativelanguage.googleapis.com/v1beta/models/{Uri.EscapeDataString(model)}:generateContent", new JsonObject
                {
                    ["contents"] = new JsonArray(new JsonObject
                    {
                        ["parts"] = new JsonArray([new JsonObject { ["text"] = prompt }, .. b64.Select(d => (JsonNode)new JsonObject
                        {
                            ["inline_data"] = new JsonObject { ["mime_type"] = "image/jpeg", ["data"] = d },
                        })]),
                    }),
                    ["generationConfig"] = new JsonObject { ["responseMimeType"] = "application/json" },
                });
                req.Headers.Add("x-goog-api-key", apiKey);
                break;
        }
        return req;
    }

    static HttpRequestMessage Post(string url, JsonNode body) =>
        new(HttpMethod.Post, url) { Content = new StringContent(body.ToJsonString(), Encoding.UTF8, "application/json") };

    public static string ExtractText(AiProvider provider, string json)
    {
        string? text;
        try
        {
            var root = JsonNode.Parse(json)!;
            text = provider switch
            {
                AiProvider.Anthropic => string.Concat(root["content"]!.AsArray().Select(p => p?["text"]?.GetValue<string>())),
                AiProvider.OpenAI => root["choices"]![0]!["message"]!["content"]!.GetValue<string>(),
                _ => string.Concat(root["candidates"]![0]!["content"]!["parts"]!.AsArray().Select(p => p?["text"]?.GetValue<string>())),
            };
        }
        catch (Exception e) when (e is JsonException or NullReferenceException or InvalidOperationException or ArgumentOutOfRangeException or FormatException)
        {
            throw new AiException("Réponse inattendue du fournisseur.");
        }
        return string.IsNullOrWhiteSpace(text) ? throw new AiException("Réponse vide de l'IA.") : text;
    }

    /// <summary>Le message d'erreur que renvoient les trois API : <c>{"error":{"message":…}}</c>.</summary>
    public static string ErrorMessage(string body)
    {
        try { return JsonNode.Parse(body)?["error"]?["message"]?.GetValue<string>() ?? Shorten(body); }
        catch (Exception e) when (e is JsonException or InvalidOperationException) { return Shorten(body); }
    }

    static string Shorten(string s) => s.Length > 200 ? s[..200] + "…" : s;
}

public static class StoryboardPrompt
{
    public static string Build(string goal, int imageCount) => $$"""
        Tu écris le plan d'une courte vidéo de démonstration (en français) à partir de {{imageCount}} captures d'écran, fournies dans l'ordre : image 1 à image {{imageCount}}.
        Objectif de la vidéo : {{(string.IsNullOrWhiteSpace(goal) ? "expliquer clairement ce que montrent ces captures" : goal.Trim())}}

        Réponds uniquement par un objet JSON, sans texte autour :
        {"scenes":[{"image":1,"seconds":4,"caption":"…","focus":[x,y,w,h]}]}
        - Un plan par capture utile, dans l'ordre de la démonstration ; une capture peut revenir avec un focus différent ; on peut en omettre.
        - "image" : numéro de la capture, à partir de 1.
        - "seconds" : durée du plan, entre 2 et 8.
        - "caption" : légende courte (moins de 90 caractères) qui dit quoi regarder ou quoi faire.
        - "focus" : zone à agrandir, en fractions de l'image (0 à 1) : x, y = coin haut-gauche, w, h = taille (au moins 0.2). Mets null pour montrer toute l'image.
        """;
}
