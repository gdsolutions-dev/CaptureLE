using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices.WindowsRuntime;
using System.Text;
using Windows.Media.Core;
using Windows.Media.MediaProperties;
using Windows.Media.Transcoding;
using CaptureLE.Core;

namespace CaptureLE.Video;

/// <summary>Encode la vidéo (MP4 ou GIF) en envoyant les images brutes à ffmpeg. Meilleure qualité et seul moyen d'obtenir un GIF.</summary>
static class FfmpegExporter
{
    /// <summary>Le ffmpeg réglé dans les Préférences, sinon le premier du PATH ; null s'il n'y en a pas.</summary>
    public static string? Find(string? configured)
    {
        if (!string.IsNullOrWhiteSpace(configured) && File.Exists(configured)) return configured;
        foreach (var dir in (Environment.GetEnvironmentVariable("PATH") ?? "").Split(Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries))
        {
            try
            {
                var candidate = Path.Combine(dir.Trim('"'), "ffmpeg.exe");
                if (File.Exists(candidate)) return candidate;
            }
            catch (ArgumentException) { } // entrée du PATH invalide
        }
        return null;
    }

    public static async Task ExportAsync(string ffmpeg, Storyboard sb, Func<FrameSpec, PixelBuffer> render, string output, bool gif,
        IProgress<double> progress, CancellationToken ct)
    {
        var psi = new ProcessStartInfo(ffmpeg)
        {
            RedirectStandardInput = true,
            RedirectStandardError = true,
            UseShellExecute = false,
            CreateNoWindow = true,
        };
        foreach (var a in new[] { "-y", "-hide_banner", "-loglevel", "error", "-f", "rawvideo", "-pix_fmt", "bgra", "-video_size", $"{sb.Width}x{sb.Height}", "-framerate", sb.Fps.ToString(), "-i", "-" })
            psi.ArgumentList.Add(a);
        if (gif)
            foreach (var a in new[] { "-vf", "fps=15,scale=960:-1:flags=lanczos,split[a][b];[a]palettegen[p];[b][p]paletteuse" }) psi.ArgumentList.Add(a);
        else
            foreach (var a in new[] { "-c:v", "libx264", "-preset", "medium", "-crf", "20", "-pix_fmt", "yuv420p", "-movflags", "+faststart" }) psi.ArgumentList.Add(a);
        psi.ArgumentList.Add(output);

        using var proc = Process.Start(psi) ?? throw new IOException("ffmpeg n'a pas démarré.");
        var err = new StringBuilder();
        proc.ErrorDataReceived += (_, e) => { if (e.Data != null) lock (err) err.AppendLine(e.Data); };
        proc.BeginErrorReadLine();
        using var kill = ct.Register(() => { try { proc.Kill(true); } catch (InvalidOperationException) { } });
        try
        {
            int total = Timeline.FrameCount(sb), n = 0;
            var stdin = proc.StandardInput.BaseStream;
            foreach (var spec in Timeline.Frames(sb))
            {
                ct.ThrowIfCancellationRequested();
                await stdin.WriteAsync(render(spec).Pixels, ct);
                progress.Report(++n / (double)total);
            }
            stdin.Close();
            await proc.WaitForExitAsync(ct);
        }
        catch (IOException) when (proc.HasExited) { } // ffmpeg s'est arrêté avant la fin : l'erreur est dans le code de sortie
        catch
        {
            if (!proc.HasExited) proc.Kill(true);
            await proc.WaitForExitAsync(); // il tient encore le fichier tant qu'il n'est pas parti
            TryDelete(output);
            throw;
        }
        if (proc.ExitCode != 0)
        {
            TryDelete(output);
            string msg;
            lock (err) msg = err.ToString().Trim();
            throw new IOException("ffmpeg a échoué : " + (msg.Length > 400 ? msg[^400..] : msg));
        }
    }

    internal static void TryDelete(string path)
    {
        try { File.Delete(path); } catch (IOException) { } catch (UnauthorizedAccessException) { }
    }
}

/// <summary>Encode le MP4 (H.264) avec Windows seul (Media Foundation) : aucun programme à installer. Pas de GIF.</summary>
static class NativeMp4Exporter
{
    /// <summary>Media Foundation lit le BGRA brut de bas en haut (comme un BMP) : sans cela la vidéo serait à l'envers.</summary>
    static byte[] FlipRows(byte[] pixels, int stride)
    {
        var flipped = new byte[pixels.Length];
        for (int y = 0, rows = pixels.Length / stride; y < rows; y++)
            Buffer.BlockCopy(pixels, y * stride, flipped, (rows - 1 - y) * stride, stride);
        return flipped;
    }

    public static async Task ExportAsync(Storyboard sb, Func<FrameSpec, PixelBuffer> render, string output, IProgress<double> progress, CancellationToken ct)
    {
        uint w = (uint)sb.Width, h = (uint)sb.Height;
        var input = VideoEncodingProperties.CreateUncompressed(MediaEncodingSubtypes.Bgra8, w, h);
        input.FrameRate.Numerator = (uint)sb.Fps;
        input.FrameRate.Denominator = 1;
        var source = new MediaStreamSource(new VideoStreamDescriptor(input)) { BufferTime = TimeSpan.Zero, CanSeek = false };

        int total = Timeline.FrameCount(sb), index = 0;
        using var frames = Timeline.Frames(sb).GetEnumerator();
        Exception? failure = null;
        source.Starting += (_, a) => a.Request.SetActualStartPosition(TimeSpan.Zero);
        source.SampleRequested += (_, a) =>
        {
            try
            {
                if (ct.IsCancellationRequested || !frames.MoveNext()) return; // pas d'échantillon = fin du flux
                var sample = MediaStreamSample.CreateFromBuffer(FlipRows(render(frames.Current).Pixels, (int)w * 4).AsBuffer(), TimeSpan.FromTicks(index * 10_000_000L / sb.Fps));
                sample.Duration = TimeSpan.FromTicks(10_000_000L / sb.Fps);
                a.Request.Sample = sample;
                progress.Report(++index / (double)total);
            }
            catch (Exception e) { failure = e; } // ne pas laisser remonter dans le thread de Media Foundation
        };

        var profile = MediaEncodingProfile.CreateMp4(VideoEncodingQuality.HD1080p);
        profile.Audio = null;
        profile.Video.Width = w;
        profile.Video.Height = h;
        profile.Video.FrameRate.Numerator = (uint)sb.Fps;
        profile.Video.FrameRate.Denominator = 1;
        profile.Video.Bitrate = (uint)Math.Min(uint.MaxValue, (long)w * h * sb.Fps / 8); // ~8 Mb/s en 1080p30 : net sur du texte

        try
        {
            using var file = new FileStream(output, FileMode.Create, FileAccess.ReadWrite, FileShare.None);
            var prepared = await new MediaTranscoder { HardwareAccelerationEnabled = true }
                .PrepareMediaStreamSourceTranscodeAsync(source, file.AsRandomAccessStream(), profile);
            if (!prepared.CanTranscode) throw new IOException("Windows ne peut pas encoder cette vidéo : " + prepared.FailureReason);
            await prepared.TranscodeAsync().AsTask(ct);
        }
        catch (Exception e)
        {
            FfmpegExporter.TryDelete(output);
            // Une image qui n'a pas pu être dessinée arrête l'encodeur avec une erreur obscure : on rend la vraie cause.
            if (failure != null && e is not OperationCanceledException) throw new IOException("Création des images impossible : " + failure.Message, failure);
            throw;
        }
    }
}
