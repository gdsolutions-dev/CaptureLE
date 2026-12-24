using System.Net;
using CaptureLE.Core;

namespace CaptureLE.Tests;

public class VideoTests
{
    static Storyboard Board(params (double Seconds, RectD? Focus)[] scenes) =>
        new() { Fps = 10, Scenes = [.. scenes.Select((s, i) => new Scene { Image = i, Seconds = s.Seconds, Focus = s.Focus })] };

    [Fact]
    public void Timeline_OneFramePerSecondOfEachScene_FadeOnlyAtSceneStart()
    {
        var sb = Board((1, null), (2, null));
        var frames = Timeline.Frames(sb).ToList();
        Assert.Equal(30, frames.Count);
        Assert.Equal(30, Timeline.FrameCount(sb));
        Assert.All(frames.Take(10), f => Assert.Equal(-1, f.FadeFrom)); // premier plan : jamais de fondu
        Assert.Equal(0, frames[10].FadeFrom);                            // 2e plan : fondu depuis le 1er…
        Assert.Equal(1.0, frames[10].FadeAlpha);
        Assert.Equal(-1, frames[14].FadeFrom);                           // …sur 0,4 s seulement
        Assert.Equal(0.0, frames[10].T);
        Assert.Equal(1.0, frames[^1].T);
    }

    [Fact]
    public void Timeline_ShortSceneStillHasAFrame()
    {
        var sb = new Storyboard { Fps = 10, Scenes = [new Scene { Seconds = 0.01 }] };
        Assert.Single(Timeline.Frames(sb));
    }

    [Fact]
    public void Storyboard_WidthIsEvenAnd16By9()
    {
        Assert.Equal(1920, new Storyboard { Height = 1080 }.Width);
        Assert.Equal(1280, new Storyboard { Height = 720 }.Width);
        Assert.Equal(0, new Storyboard { Height = 481 }.Width % 2);
    }

    [Fact]
    public void Camera_NoFocus_ShowsWholeImageLetterboxed()
    {
        var v = Camera.ViewAt(null, 0.5, 800, 600); // 4:3 dans un cadre 16:9 : marges à gauche et à droite
        Assert.Equal(600 * 16.0 / 9, v.W, 6);
        Assert.Equal(600, v.H, 6);
        Assert.Equal((800 - v.W) / 2, v.X, 6);
        Assert.Equal(0, v.Y, 6);
    }

    [Fact]
    public void Camera_Focus_StartsWideEndsOnFocus_StaysInsideImage()
    {
        var focus = new RectD(0.6, 0.6, 0.3, 0.3);
        var start = Camera.ViewAt(focus, 0, 1600, 900);
        Assert.Equal(1600, start.W, 6);
        var end = Camera.ViewAt(focus, 1, 1600, 900);
        Assert.True(end.W < 1600 * 0.6);
        Assert.Equal(16.0 / 9, end.W / end.H, 6);
        Assert.InRange(end.X, 0, 1600 - end.W);
        Assert.InRange(end.Y, 0, 900 - end.H);
        // Le zoom n'avance jamais à l'envers.
        double prev = double.MaxValue;
        for (double t = 0; t <= 1; t += 0.05) { var w = Camera.ViewAt(focus, t, 1600, 900).W; Assert.True(w <= prev + 1e-9); prev = w; }
    }

    [Fact]
    public void Camera_FocusAtImageEdge_IsShiftedBackInside()
    {
        var v = Camera.ViewAt(new RectD(0.9, 0.9, 0.1, 0.1), 1, 1600, 900);
        Assert.True(v.X + v.W <= 1600 + 1e-6);
        Assert.True(v.Y + v.H <= 900 + 1e-6);
    }

    [Fact]
    public void Parse_ReadsScenes_ClampsAndDropsInvalidImages()
    {
        const string json = """
            Voici le plan :
            ```json
            {"scenes":[
              {"image":1,"seconds":4,"caption":" Cliquez ici ","focus":[0.1,0.2,0.3,0.4]},
              {"image":9,"seconds":4,"caption":"hors liste"},
              {"image":2,"seconds":99,"caption":"x","focus":[0.9,0.9,0.01,0.01]},
              {"image":2,"focus":[0,0,1,1]}
            ]}
            ```
            """;
        var s = StoryboardJson.Parse(json, 2);
        Assert.Equal(3, s.Count);
        Assert.Equal("Cliquez ici", s[0].Caption);
        Assert.Equal(new RectD(0.1, 0.2, 0.3, 0.4), s[0].Focus);
        Assert.Equal(15, s[1].Seconds);
        Assert.Equal(StoryboardJson.MinFocus, s[1].Focus!.Value.W, 6);
        Assert.InRange(s[1].Focus!.Value.X + s[1].Focus!.Value.W, 0, 1.000001);
        Assert.Equal(3, s[2].Seconds);   // durée absente → 3 s
        Assert.Null(s[2].Focus);         // toute l'image : pas de zoom
    }

    [Theory]
    [InlineData("pas de json")]
    [InlineData("{\"scenes\":[]}")]
    [InlineData("{\"scenes\":[{\"image\":5}]}")]
    [InlineData("{\"scenes\": oups}")]
    public void Parse_NoUsablePlan_Throws(string text) =>
        Assert.Throws<FormatException>(() => StoryboardJson.Parse(text, 2));

    [Fact]
    public void Secrets_RoundTrip_AndGarbageGivesEmpty()
    {
        var stored = Secrets.Protect("sk-test-123");
        Assert.DoesNotContain("sk-test", stored);
        Assert.Equal("sk-test-123", Secrets.Unprotect(stored));
        Assert.Equal("", Secrets.Unprotect("pas chiffré"));
        Assert.Equal("", Secrets.Unprotect("dpapi:!!"));
    }

    [Fact]
    public void Settings_KeysAreStoredEncrypted_AndModelsDefault()
    {
        var path = Path.Combine(Path.GetTempPath(), "capturele-test-" + Guid.NewGuid() + ".json");
        try
        {
            var s = new AppSettings();
            s.SetAiKey(AiProvider.Gemini, "AIza-secret");
            s.AiProvider = AiProvider.Gemini;
            s.Save(path);
            Assert.DoesNotContain("AIza-secret", File.ReadAllText(path));
            var back = AppSettings.Load(path);
            Assert.Equal(AiProvider.Gemini, back.AiProvider);
            Assert.Equal("AIza-secret", back.AiKey(AiProvider.Gemini));
            Assert.Equal("", back.AiKey(AiProvider.OpenAI));
            Assert.Equal(AiClient.DefaultModel(AiProvider.OpenAI), back.AiModel(AiProvider.OpenAI));
            back.SetAiKey(AiProvider.Gemini, "");
            Assert.Equal("", back.AiKey(AiProvider.Gemini));
        }
        finally { File.Delete(path); }
    }

    sealed class Stub(HttpStatusCode code, string body) : HttpMessageHandler
    {
        public HttpRequestMessage? Seen;
        public string? SeenBody;
        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
        {
            Seen = request;
            SeenBody = request.Content is null ? null : await request.Content.ReadAsStringAsync(ct);
            return new HttpResponseMessage(code) { Content = new StringContent(body) };
        }
    }

    static readonly byte[][] Img = [[1, 2, 3]];

    [Fact]
    public async Task Anthropic_SendsKeyAndImage_ReadsText()
    {
        var stub = new Stub(HttpStatusCode.OK, """{"content":[{"type":"text","text":"{\"scenes\":[]}"}]}""");
        var text = await new AiClient(new HttpClient(stub), AiProvider.Anthropic, "KEY", "m1").CompleteJsonAsync("hello", Img);
        Assert.Equal("{\"scenes\":[]}", text);
        Assert.Equal("api.anthropic.com", stub.Seen!.RequestUri!.Host);
        Assert.Equal("KEY", stub.Seen.Headers.GetValues("x-api-key").Single());
        Assert.Contains("\"model\":\"m1\"", stub.SeenBody);
        Assert.Contains("image/jpeg", stub.SeenBody);
        Assert.Contains(Convert.ToBase64String(Img[0]), stub.SeenBody);
    }

    [Fact]
    public async Task OpenAi_UsesBearer_ReadsChoice()
    {
        var stub = new Stub(HttpStatusCode.OK, """{"choices":[{"message":{"content":"ok"}}]}""");
        var text = await new AiClient(new HttpClient(stub), AiProvider.OpenAI, "KEY", "gpt").CompleteJsonAsync("hello", Img);
        Assert.Equal("ok", text);
        Assert.Equal("Bearer KEY", stub.Seen!.Headers.Authorization!.ToString());
        Assert.Contains("data:image/jpeg;base64,", stub.SeenBody);
    }

    [Fact]
    public async Task Gemini_KeyInHeaderNotUrl_ReadsParts()
    {
        var stub = new Stub(HttpStatusCode.OK, """{"candidates":[{"content":{"parts":[{"text":"a"},{"text":"b"}]}}]}""");
        var text = await new AiClient(new HttpClient(stub), AiProvider.Gemini, "KEY", "gemini-x").CompleteJsonAsync("hello", Img);
        Assert.Equal("ab", text);
        Assert.DoesNotContain("KEY", stub.Seen!.RequestUri!.ToString());
        Assert.Equal("KEY", stub.Seen.Headers.GetValues("x-goog-api-key").Single());
        Assert.Contains("gemini-x:generateContent", stub.Seen.RequestUri.ToString());
    }

    [Fact]
    public async Task ApiError_SurfacesProviderMessage()
    {
        var stub = new Stub(HttpStatusCode.Unauthorized, """{"error":{"message":"invalid x-api-key"}}""");
        var e = await Assert.ThrowsAsync<AiException>(() => new AiClient(new HttpClient(stub), AiProvider.Anthropic, "bad", "m").CompleteJsonAsync("p", Img));
        Assert.Contains("401", e.Message);
        Assert.Contains("invalid x-api-key", e.Message);
    }

    [Fact]
    public async Task UnexpectedBody_ThrowsAiException()
    {
        var stub = new Stub(HttpStatusCode.OK, "{}");
        await Assert.ThrowsAsync<AiException>(() => new AiClient(new HttpClient(stub), AiProvider.OpenAI, "k", "m").CompleteJsonAsync("p", Img));
    }

    [Fact]
    public void Prompt_MentionsImageCountAndGoal()
    {
        var p = StoryboardPrompt.Build("montrer la facturation", 3);
        Assert.Contains("3 captures", p);
        Assert.Contains("montrer la facturation", p);
        Assert.Contains("{\"scenes\"", p); // les accolades du JSON d'exemple ne sont pas mangées par l'interpolation
    }
}
