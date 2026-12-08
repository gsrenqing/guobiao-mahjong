using Android.Content;
using Android.Media;
using GuoBiaoMahjong;
using System;
using System.Collections.Generic;
using System.IO;
using System.Threading;

namespace GuoBiaoMahjong.Android
{
    /// <summary>
    /// v2.5 安卓语音（SoundPool 版）：启动时把 Assets/voice 内的 mp3 一次性预加载进 SoundPool，
    /// 播放走近零延迟的内存解码，不再每条 new/Prepare/Dispose MediaPlayer，避免慢设备上
    /// 播放器准备延迟堆积、语音来不及播就被中断。
    /// 对外接口与旧版一致：PlayTile / PlayVoice / PlayNag / StopNag / StopAll / Shutdown。
    /// </summary>
    public static class DroidVoice
    {
        const int MaxStreams = 4;
        const int SfxRate = 22050;

        static SoundPool pool;
        static readonly Dictionary<string, int> soundIds = new Dictionary<string, int>();
        static int nagStreamId = 0;
        static readonly object voiceSync = new object();
        static volatile bool shutdown;
        static Context appCtx;
        static MediaPlayer musicPlayer;

        static readonly string[] MaleVoices = { "Nag01", "Nag03", "Nag06", "Nag08" };
        static readonly string[] FemaleVoices = { "Nag02", "Nag04", "Nag07" };
        static int maleIdx, femaleIdx;

        static readonly string[] ActRes = { "ActChi", "ActPeng", "ActGang", "ActHu", "ActZimo" };
        static readonly string[] ActKey = { "吃", "碰", "杠", "胡了", "自摸" };

        public static void Init(Context c)
        {
            shutdown = false;
            appCtx = c;
            var attrs = new AudioAttributes.Builder()
                .SetUsage(AudioUsageKind.Game)
                .SetContentType(AudioContentType.Speech)
                .Build();
            pool = new SoundPool.Builder()
                .SetMaxStreams(MaxStreams)
                .SetAudioAttributes(attrs)
                .Build();

            // 直接从 Assets 预加载，不落内部存储；Load 为异步，加载完成后即可低延迟播放
            try
            {
                foreach (string asset in c.Assets.List("voice"))
                {
                    if (!asset.EndsWith(".mp3", StringComparison.OrdinalIgnoreCase)) continue;
                    string key = asset.Substring(0, asset.Length - 4);
                    try
                    {
                        using (var fd = c.Assets.OpenFd("voice/" + asset))
                        {
                            int id = pool.Load(fd, 1);
                            if (id > 0) soundIds[key] = id;
                        }
                    }
                    catch (Exception) { /* 单条缺失不影响其余 */ }
                }
            }
            catch (Exception) { }
        }

        static string ResKey(string res)
        {
            if (string.IsNullOrEmpty(res)) return null;
            if (res.StartsWith("Tile") || res.StartsWith("Act") || res.StartsWith("Nag"))
                return res;
            return null;
        }

        /// <summary>动作语音：Game.Voice 委托入口（动作名 + 发声者性别，与 Windows 版一致）</summary>
        public static void PlayVoice(string act, bool male)
        {
            if (!Settings.SfxOn) return;
            for (int i = 0; i < ActKey.Length; i++)
                if (act == ActKey[i]) { PlayRes(ActRes[i] + (male ? "m" : "f"), false); return; }
        }

        /// <summary>报牌面：由 UI 层在 FocusTile 变化时调用</summary>
        public static void PlayTile(int tile, bool male)
        {
            if (tile < 0 || tile > 33 || !Settings.SfxOn) return;
            PlayRes("Tile" + tile.ToString("00") + (male ? "m" : "f"), false);
        }

        public static string VoiceFor(bool male)
        {
            return male ? MaleVoices[maleIdx++ % MaleVoices.Length] : FemaleVoices[femaleIdx++ % FemaleVoices.Length];
        }

        public static void PlayNag(string res) { PlayRes(res, true); }

        static void PlayRes(string res, bool cancellable)
        {
            if (shutdown || pool == null || !Settings.SfxOn) return;
            string key = ResKey(res);
            if (key == null || !soundIds.TryGetValue(key, out int soundId) || soundId == 0) return;

            float vol = Math.Max(0f, Math.Min(1f, Settings.SfxVol / 100f));
            lock (voiceSync)
            {
                // 催促语音不叠放：新催促先停掉上一段未播完的催促
                if (cancellable && nagStreamId != 0)
                {
                    try { pool.Stop(nagStreamId); } catch { }
                    nagStreamId = 0;
                }
                int stream = pool.Play(soundId, vol, vol, 1, 0, 1f);
                if (cancellable) nagStreamId = stream;
            }
        }

        /// <summary>
        /// 与 Windows Sound.Sfx 同波形表的合成音效（每条音效一个独立静态 AudioTrack，后台线程播完即释放）。
        /// 不再复用共享 Stream 轨道：旧方案在 Stop/Flush 后部分设备上首缓冲会被丢弃，
        /// 表现为开局洗牌/发牌等短音效无声；独立通道与 PC 版「每条音效独立出声通道」模型一致。
        /// </summary>
        public static void PlaySfx(string name)
        {
            if (!Settings.SfxOn || Settings.SfxVol <= 0 || string.IsNullOrEmpty(name)) return;
            StopNag();   // 玩家任何操作都丢弃未开播的催促，与 PC 版 Sound.Sfx 一致
            double[] wave = MakeSfxWave(name);
            if (wave == null) return;
            byte[] pcm = ToPcm16(wave, Math.Max(0, Math.Min(100, Settings.SfxVol)) / 100f);
            int durMs = (int)(wave.Length * 1000L / SfxRate) + 80;
            byte[] pcmCopy = (byte[])pcm.Clone();
            // 后台线程完成建轨/播放/释放，避免阻塞 UI 线程；静态轨道专为短音效设计
            ThreadPool.QueueUserWorkItem(delegate
            {
                AudioTrack at = null;
                try
                {
                    int buf = Math.Max(AudioTrack.GetMinBufferSize(SfxRate, ChannelOut.Mono, Encoding.Pcm16bit),
                        pcmCopy.Length);
                    at = new AudioTrack(global::Android.Media.Stream.Music, SfxRate, ChannelOut.Mono,
                        Encoding.Pcm16bit, buf, AudioTrackMode.Static);
                    at.Write(pcmCopy, 0, pcmCopy.Length);
                    at.Play();
                    Thread.Sleep(durMs);
                }
                catch (Exception) { }
                finally
                {
                    try { if (at != null) { at.Stop(); at.Release(); } } catch { }
                }
            });
        }

        static double[] MakeSfxWave(string name)
        {
            int len = SfxRate / 5;
            double[] a = new double[len];
            Random r = new Random();
            switch (name)
            {
                case "ding": len = SfxRate / 3; a = new double[len]; Tone(a, 1568, 0.85, 0.20); Tone(a, 2093, 0.70, 0.18, 0.05); break;
                case "shuffle": len = SfxRate * 3 / 5; a = new double[len]; Noise(a, r, 1.00, 0.010); break;
                case "deal": len = SfxRate / 12; a = new double[len]; Noise(a, r, 0.95, 0.055); break;
                case "discard": Tone(a, 620, 1.00, 0.055); Noise(a, r, 0.55, 0.030); break;
                case "claim": Tone(a, 760, 0.55, 0.045); Tone(a, 980, 0.42, 0.060, 0.09); break;
                case "gang": Tone(a, 180, 0.85, 0.16); Tone(a, 260, 0.50, 0.12); break;
                case "coin": len = SfxRate / 2; a = new double[len]; Tone(a, 1976, 0.55, 0.18); Tone(a, 2637, 0.45, 0.16, 0.12); break;
                case "win": Arp(a); break;
                case "draw": Tone(a, 210, 0.55, 0.30); break;
                case "click": Tone(a, 880, 0.40, 0.035); break;
                case "notify": Tone(a, 660, 0.50, 0.10); Tone(a, 880, 0.45, 0.10, 0.14); break;
                default: return null;
            }
            return a;
        }

        static void Tone(double[] a, double f, double amp, double dur, double offset)
        {
            int start = (int)(offset * SfxRate);
            int n = Math.Min((int)(dur * SfxRate), a.Length - start);
            if (n <= 0) return;
            for (int i = 0; i < n; i++)
            {
                double env = Math.Exp(-4.0 * i / n);
                a[start + i] += amp * env * Math.Sin(2 * Math.PI * f * i / SfxRate);
            }
        }

        static void Tone(double[] a, double f, double amp, double dur) { Tone(a, f, amp, dur, 0); }

        static void Noise(double[] a, Random r, double amp, double dur)
        {
            int n = Math.Min((int)(dur * SfxRate), a.Length);
            double last = 0;
            for (int i = 0; i < n; i++)
            {
                double env = Math.Exp(-3.0 * i / n);
                last = last * 0.55 + (r.NextDouble() * 2 - 1) * 0.45;
                a[i] += amp * env * last;
            }
        }

        static void Arp(double[] a)
        {
            int[] ns = { 523, 659, 784, 1047 };
            for (int k = 0; k < ns.Length; k++)
            {
                int st = k * SfxRate / 10;
                if (st >= a.Length) break;
                int n = Math.Min(SfxRate / 6, a.Length - st);
                for (int i = 0; i < n; i++)
                {
                    double env = Math.Exp(-3.5 * i / n);
                    a[st + i] += 0.50 * env * Math.Sin(2 * Math.PI * ns[k] * i / SfxRate);
                }
            }
        }

        static byte[] ToPcm16(double[] wave, float vol)
        {
            byte[] pcm = new byte[wave.Length * 2];
            for (int i = 0; i < wave.Length; i++)
            {
                int v = (int)(Math.Max(-1, Math.Min(1, wave[i] * vol)) * 30000);
                pcm[i * 2] = (byte)(v & 0xFF);
                pcm[i * 2 + 1] = (byte)((v >> 8) & 0xFF);
            }
            return pcm;
        }

        /// <summary>阶梯庆祝 / 离场背景音乐：独立 MediaPlayer 通道，单曲播完自动释放。</summary>
        public static void PlayMusic(bool happy)
        {
            PlayAsset(happy ? "music/MusicCelebrate.wav" : "music/MusicMourn.wav");
        }

        /// <summary>打穿游戏通关背景音乐（约 39.4s 天涯海角旋律，循环播放）。</summary>
        public static void PlayClearMusic()
        {
            PlayAsset("music/MusicClear.wav", true);
        }

        static void PlayAsset(string asset, bool loop = false)
        {
            if (!Settings.SfxOn || shutdown || appCtx == null) return;
            StopMusic();
            MediaPlayer mp = null;
            try
            {
                using (var afd = appCtx.Assets.OpenFd(asset))
                {
                    mp = new MediaPlayer();
                    mp.SetDataSource(afd.FileDescriptor, afd.StartOffset, afd.Length);
                    mp.Prepare();
                    mp.Looping = loop;   // Prepare 之后再设置，确保循环标志生效；单曲为 false
                    MediaPlayer captured = mp;
                    if (!loop)
                    {
                        // 单曲播完即释放：完成回调先于 Start 绑定，并用身份校验避免误关后续播放器
                        mp.Completion += delegate
                        {
                            lock (voiceSync)
                            {
                                if (ReferenceEquals(musicPlayer, captured))
                                {
                                    try { captured.Stop(); captured.Release(); } catch { }
                                    musicPlayer = null;
                                }
                            }
                        };
                    }
                    musicPlayer = mp;
                    mp.Start();
                }
            }
            catch (Exception) { /* 单条音乐缺失不影响对局 */ }
        }

        public static void StopMusic()
        {
            lock (voiceSync)
            {
                if (musicPlayer != null)
                {
                    try { musicPlayer.Stop(); musicPlayer.Release(); } catch { }
                    musicPlayer = null;
                }
            }
        }

        public static void StopAll()
        {
            StopNag();
            StopMusic();
        }

        public static void StopNag()
        {
            lock (voiceSync)
            {
                if (nagStreamId != 0)
                {
                    try { pool?.Stop(nagStreamId); } catch { }
                    nagStreamId = 0;
                }
            }
        }

        public static void Shutdown()
        {
            shutdown = true;
            StopAll();
            StopMusic();
            lock (voiceSync)
            {
                if (pool != null) { try { pool.Release(); } catch { } pool = null; }
            }
        }
    }
}
