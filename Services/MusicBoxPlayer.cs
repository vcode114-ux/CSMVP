using ClassIsland.Core.Abstractions.Services;
using NAudio.Wave;

namespace CSMVP.Services;

/// <summary>
/// 音乐盒播放。m4a/aac 通过 Windows Media Foundation 解码为 PCM，
/// 再交给 ClassIsland 的 <see cref="IAudioService"/> 播放，避免自带一套播放设备。
/// </summary>
public class MusicBoxPlayer
{
    private readonly IAudioService _audioService;
    private CancellationTokenSource? _cts;
    private readonly object _gate = new();

    public MusicBoxPlayer(IAudioService audioService)
    {
        _audioService = audioService;
    }

    /// <summary>正在播放。</summary>
    public bool IsPlaying { get; private set; }

    /// <summary>解码成 16bit PCM WAV 内存流；失败返回 null。</summary>
    public static Stream? TryDecodeToWave(string filePath)
    {
        try
        {
            using var fs = new FileStream(filePath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
            using var reader = new StreamMediaFoundationReader(fs);
            var pcm = new WaveFormat(reader.WaveFormat.SampleRate, 16, reader.WaveFormat.Channels);
            using var resampler = new MediaFoundationResampler(reader, pcm);
            resampler.ResamplerQuality = 60;

            var memory = new MemoryStream();
            WaveFileWriter.WriteWavFileToStream(memory, resampler);
            memory.Position = 0;
            return memory;
        }
        catch (Exception ex)
        {
            Log.Error("解码音频失败", ex);
            return null;
        }
    }

    /// <summary>播放指定音乐盒文件（异步、不阻塞调用方）。</summary>
    public void Play(string filePath, double volume)
    {
        Stop();

        var cts = new CancellationTokenSource();
        lock (_gate)
        {
            _cts = cts;
            IsPlaying = true;
        }

        var v = (float)Math.Clamp(volume, 0d, 1d);
        _ = Task.Run(async () =>
        {
            Stream? stream = null;
            try
            {
                Log.Info($"开始解码音乐盒：{filePath}");
                stream = TryDecodeToWave(filePath);
                if (stream == null)
                {
                    Log.Error("解码结果为空，跳过播放。");
                    return;
                }

                Log.Info($"解码完成，共 {stream.Length} 字节，开始播放（音量 {v:0.00}）。");
                await _audioService.PlayAudioAsync(stream, v, cts.Token);
                Log.Info("播放结束。");
            }
            catch (OperationCanceledException)
            {
                Log.Info("播放被取消。");
            }
            catch (Exception ex)
            {
                Log.Error("播放音频失败", ex);
            }
            finally
            {
                lock (_gate)
                {
                    if (_cts == cts)
                    {
                        IsPlaying = false;
                        _cts = null;
                    }
                }

                stream?.Dispose();
                cts.Dispose();
            }
        });
    }

    /// <summary>停止播放。</summary>
    public void Stop()
    {
        CancellationTokenSource? cts;
        lock (_gate)
        {
            cts = _cts;
            _cts = null;
            IsPlaying = false;
        }

        try
        {
            cts?.Cancel();
        }
        catch
        {
            // 忽略取消异常。
        }
    }
}
