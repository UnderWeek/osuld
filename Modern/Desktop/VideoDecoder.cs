using System;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading;
using FFmpeg.AutoGen;
using SkiaSharp;
using static FFmpeg.AutoGen.ffmpeg;

namespace Osuld;

// Run exclusively on the Cinema worker. FFmpeg never gets a filesystem
// path or network URL. All reads and seeks stay inside one chart file.
internal sealed unsafe class VideoDecoder : IVideoDecoder
{
    private readonly Stream input;
    private readonly CancellationToken token;
    private readonly avio_alloc_context_read_packet read;
    private readonly avio_alloc_context_seek seek;
    private AVFormatContext* format;
    private AVIOContext* io;
    private AVCodecContext* codec;
    private AVFrame* frame;
    private AVPacket* packet;
    private SwsContext* scaler;
    private int index;
    private double tick;
    private long? first;
    private bool draining;
    private readonly byte*[] destination = new byte*[4];
    private readonly int[] stride = new int[4];

    static VideoDecoder()
    {
        string root = AppContext.BaseDirectory;
        string rid = OperatingSystem.IsMacOS() ? "osx" : RuntimeInformation.RuntimeIdentifier;
        string native = Path.Join(root, "runtimes", rid, "native");
        RootPath = Directory.Exists(native) ? native : root;
        av_log_set_level(AV_LOG_ERROR);
    }

    private VideoDecoder(Stream input, CancellationToken token)
    {
        this.input = input;
        this.token = token;
        // Hold both delegates for the complete lifetime of AVIOContext.
        read = Read;
        seek = Seek;
    }

    internal static IVideoDecoder Open(Stream input, string name, CancellationToken token)
    {
        string container = Path.GetExtension(name).ToLowerInvariant() switch
        {
            ".mp4" or ".mov" or ".m4v" => "mov",
            ".mkv" or ".webm" => "matroska",
            ".avi" => "avi",
            ".flv" => "flv",
            ".wmv" or ".asf" => "asf",
            _ => null
        };
        if (container == null || !input.CanSeek) return null;
        var decoder = new VideoDecoder(input, token);
        try
        {
            decoder.Initialize(container);
            return decoder;
        }
        catch
        {
            decoder.Dispose();
            throw;
        }
    }

    private int Read(void* opaque, byte* buffer, int length)
    {
        if (token.IsCancellationRequested || length <= 0) return AVERROR_EOF;
        try
        {
            int n = input.Read(new Span<byte>(buffer, length));
            return n > 0 ? n : AVERROR_EOF;
        }
        catch (Exception) { return AVERROR_EOF; } // Never unwind across an unmanaged callback.
    }

    private long Seek(void* opaque, long offset, int mode)
    {
        if (token.IsCancellationRequested) return -1;
        try
        {
            if ((mode & AVSEEK_SIZE) != 0) return input.Length;
            long start = (mode & 3) switch
            {
                0 => 0, 1 => input.Position, 2 => input.Length, _ => throw new IOException()
            };
            long position = checked(start + offset);
            if (position < 0 || position > input.Length) return -1;
            return input.Seek(position, SeekOrigin.Begin);
        }
        catch (Exception) { return -1; }
    }

    private void Initialize(string container)
    {
        const int bufferSize = 32768;
        var demuxer = av_find_input_format(container);
        if (demuxer == null) throw new InvalidDataException("Unavailable video container.");
        format = avformat_alloc_context();
        if (format == null) throw new InvalidDataException();
        byte* buffer = (byte*)av_malloc(bufferSize);
        if (buffer == null) throw new InvalidDataException();
        io = avio_alloc_context(buffer, bufferSize, 0, null, read, default, seek);
        if (io == null) { av_free(buffer); throw new InvalidDataException(); }
        format->pb = io;
        format->flags |= AVFMT_FLAG_CUSTOM_IO;
        AVFormatContext* context = format;
        AVDictionary* options = null;
        int opened;
        try
        {
            av_dict_set(&options, "protocol_whitelist", "none", 0);
            av_dict_set(&options, "enable_drefs", "0", 0);
            opened = avformat_open_input(&context, "", demuxer, &options);
            format = context;
        }
        finally { av_dict_free(&options); }
        if (opened < 0 || avformat_find_stream_info(format, null) < 0) throw new InvalidDataException("Invalid video.");
        AVCodec* decoder = null;
        index = av_find_best_stream(format, AVMediaType.AVMEDIA_TYPE_VIDEO, -1, -1, &decoder, 0);
        if (index < 0 || decoder == null) throw new InvalidDataException("No video track.");
        var stream = format->streams[index];
        tick = stream->time_base.num * 1000d / stream->time_base.den;
        if (tick <= 0 || !double.IsFinite(tick)) throw new InvalidDataException("Invalid video clock.");
        codec = avcodec_alloc_context3(decoder);
        if (codec == null || avcodec_parameters_to_context(codec, stream->codecpar) < 0) throw new InvalidDataException();
        codec->thread_count = 2;
        codec->max_pixels = 4096 * 2304;
        if (avcodec_open2(codec, decoder, null) < 0) throw new InvalidDataException("Unsupported video codec.");
        frame = av_frame_alloc();
        packet = av_packet_alloc();
        if (frame == null || packet == null) throw new InvalidDataException();
    }

    public SKImage NextFrame(out int milliseconds)
    {
        milliseconds = 0;
        while (!token.IsCancellationRequested)
        {
            int status = avcodec_receive_frame(codec, frame);
            if (status == 0)
            {
                try
                {
                    long pts = frame->best_effort_timestamp;
                    if (pts == AV_NOPTS_VALUE) pts = frame->pts;
                    if (pts == AV_NOPTS_VALUE) continue;
                    first ??= pts;
                    milliseconds = (int)Math.Clamp(((double)pts - first.Value) * tick, 0, int.MaxValue);
                    return ConvertFrame();
                }
                finally { av_frame_unref(frame); }
            }
            if (draining || status == AVERROR_EOF) return null;
            if (av_read_frame(format, packet) < 0)
            {
                draining = true;
                avcodec_send_packet(codec, null);
                continue;
            }
            if (packet->stream_index == index) avcodec_send_packet(codec, packet);
            av_packet_unref(packet);
        }
        return null;
    }

    private SKImage ConvertFrame()
    {
        int w = frame->width, h = frame->height;
        if (w is <= 0 or > 4096 || h is <= 0 or > 4096 || frame->format < 0) throw new InvalidDataException();
        double scale = Math.Min(1, Math.Min(1920d / w, 1080d / h));
        int width = Math.Max(1, (int)Math.Round(w * scale)), height = Math.Max(1, (int)Math.Round(h * scale));
        scaler = sws_getCachedContext(scaler, w, h, (AVPixelFormat)frame->format,
            width, height, AVPixelFormat.AV_PIX_FMT_BGRA, SWS_BILINEAR, null, null, null);
        if (scaler == null) throw new InvalidDataException("Cannot convert a video frame.");
        using var bitmap = new SKBitmap(new SKImageInfo(width, height, SKColorType.Bgra8888, SKAlphaType.Opaque),
            (width * 4 + 63) & ~63);
        destination[0] = (byte*)bitmap.GetPixels();
        stride[0] = bitmap.RowBytes;
        if (destination[0] == null) throw new InvalidDataException("Missing pixel buffer.");
        int rows = sws_scale(scaler, frame->data, frame->linesize, 0, h, destination, stride);
        // The unscaled YUV -> BGRA path in the bundled ARM64 libswscale
        // returns zero even after writing the entire image.
        if (rows != height && !(rows == 0 && w == width && h == height))
            throw new InvalidDataException($"Video frame {w}x{h} (format {frame->format}), got {rows}/{height} rows.");
        bitmap.SetImmutable();
        return SKImage.FromBitmap(bitmap);
    }

    public void Dispose()
    {
        if (scaler != null) { sws_freeContext(scaler); scaler = null; }
        if (packet != null) { var p = packet; av_packet_free(&p); packet = null; }
        if (frame != null) { var f = frame; av_frame_free(&f); frame = null; }
        if (codec != null) { var c = codec; avcodec_free_context(&c); codec = null; }
        if (format != null) { var fmt = format; avformat_close_input(&fmt); format = null; }
        if (io != null)
        {
            av_free(io->buffer);
            io->buffer = null;
            var ctx = io;
            avio_context_free(&ctx);
            io = null;
        }
        GC.KeepAlive(read);
        GC.KeepAlive(seek);
    }
}
