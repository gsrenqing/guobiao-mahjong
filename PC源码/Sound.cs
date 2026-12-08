using System;
using System.Collections.Generic;
using System.IO;
using System.Media;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;

namespace GuoBiaoMahjong
{
    public static class Settings
    {
        public static bool SfxOn = true;                // 音效/语音开关（音量拉到 0 自动关闭）
        public static int SfxVol = 100;                 // 0~100（v2.4：默认 100，音效/语音均满幅输出）
        public static bool NoFanHu = true;              // 胡牌不计番数：v2.1 默认勾选，解除国标 8 番起胡限制
        public static int PlayerGender = 0;             // v2.4：玩家性别 0=女（默认） 1=男（游戏设置勾选）
        // v2.4：背景音乐已取消（连同牌桌音乐开关与设置内音乐音量选项）
    }

    // ===== 声音：代码合成音效 + 嵌入语音（催促/牌名，MCI 播放） + 系统中文语音 =====
    public static class Sound
    {
        // 注意：x64 下 uDeviceID / dwCallback / dwInstance 均为指针宽度，必须用 UIntPtr
        [DllImport("winmm.dll", EntryPoint = "midiOutOpen")]
        static extern uint midiOutOpen(out IntPtr h, UIntPtr id, UIntPtr cb, UIntPtr inst, uint flags);
        [DllImport("winmm.dll", EntryPoint = "midiOutShortMsg")]
        static extern uint midiOutShortMsg(IntPtr h, uint msg);
        [DllImport("winmm.dll", EntryPoint = "midiOutClose")]
        static extern uint midiOutClose(IntPtr h);

        static DateTime lastSfxPreview = DateTime.MinValue;

        static IntPtr hMidi = IntPtr.Zero;
        public static bool DisableMidi = false;   // 诊断/无音频设备时可降级
        static SoundPlayer player;

        public static void Init()
        {
            if (hMidi == IntPtr.Zero && !DisableMidi)
            {
                try
                {
                    IntPtr h;
                    uint rc = midiOutOpen(out h, UIntPtr.Zero, UIntPtr.Zero, UIntPtr.Zero, 0);
                    hMidi = (rc == 0 ? h : IntPtr.Zero);
                }
                catch { hMidi = IntPtr.Zero; }
            }
            if (player == null) player = new SoundPlayer();
        }

        /// <summary>拖动音效音量杆时即时生效并试听：音量 0 即关闭音效（v2.4：音乐音量已随背景音乐取消）</summary>
        public static void SetSfxVolume(int v)
        {
            Settings.SfxVol = Math.Max(0, Math.Min(100, v));
            Settings.SfxOn = Settings.SfxVol > 0;
            if ((DateTime.Now - lastSfxPreview).TotalMilliseconds < 180) return;
            lastSfxPreview = DateTime.Now;
            Sfx("click");
        }

        public static void Shutdown()
        {
            // v2.5：先停语音队列（含不可取消的即时反馈），再关闭 MCI 通道，最后清理 TEMP 缓存
            lock (voiceQueue) voiceQueue.Clear();
            if (voiceAlias != "")
            {
                try { mciSendString("close " + voiceAlias, null, 0, IntPtr.Zero); } catch { }
                voiceAlias = "";
            }
            if (hMidi != IntPtr.Zero) { try { midiOutClose(hMidi); } catch { } hMidi = IntPtr.Zero; }
            StopMusic();
            CleanupCache();
        }

        /// <summary>v2.5：清理本程序在 TEMP 的语音/音效缓存（含旧版本遗留前缀），避免跨版本陈旧缓存与垃圾堆积。
        /// 只删固定前缀的 wav，绝不触碰用户其他临时文件；逐条 try/catch 容忍文件被占用。</summary>
        public static int CleanupCache()
        {
            int removed = 0;
            try
            {
                string tp = Path.GetTempPath();
                string[] prefixes = { "swj_sfx_", "swj25_voice_", "swj_voice_" };  // 末项清理 v2.4/1.95x 历史遗留
                foreach (string f in Directory.GetFiles(tp, "*.wav"))
                {
                    string name = Path.GetFileName(f);
                    foreach (string pre in prefixes)
                    {
                        if (!name.StartsWith(pre, StringComparison.OrdinalIgnoreCase)) continue;
                        try { File.Delete(f); removed++; } catch { }   // 被占用则跳过，下次退出再清
                        break;
                    }
                }
            }
            catch { }
            return removed;
        }

        // ===== 代码合成 WAV 音效：写入临时文件后用 winmm MCI 播放（与语音同链路，兼容性最好） =====
        // v2.4：全部音效振幅提升至与新加入的牌名语音同档（接近满幅），出牌音效大幅提高
        public static void Sfx(string name)
        {
            if (!Settings.SfxOn) return;
            // v2.2：玩家任何操作都会伴随音效，顺带终止催促语音（不必等整句说完）
            StopVoice();
            try
            {
                double[] wav = MakeWave(name);
                if (wav == null) return;
                string f = SfxCacheFile(name, wav);
                if (f != null) MciPlay(f, false);
            }
            catch { }
        }

        static string SfxCacheFile(string key, double[] wav)
        {
            try
            {
                string f = Path.Combine(Path.GetTempPath(), "swj_sfx_" + key + ".wav");
                if (!File.Exists(f))
                    using (FileStream fs = new FileStream(f, FileMode.Create)) WriteWav(fs, wav);
                return f;
            }
            catch { return null; }
        }

        [DllImport("winmm.dll", EntryPoint = "mciSendString", CharSet = CharSet.Auto)]
        static extern int mciSendString(string cmd, StringBuilder ret, int len, IntPtr hwnd);
        static int mciSeq;
        static string voiceAlias = "";
        static string musicAlias = "";
        static bool musicLoop;

        /// <summary>winmm MCI 播放 wav 文件；isVoice=true 时占用语音通道（可被下一段中断）。
        /// v2.4：播放前把波形输出音量拉满（0~1000），保证语音/音效满幅输出</summary>
        static void MciPlay(string path, bool isVoice)
        {
            if (isVoice) StopVoice();
            string alias = "swj" + (mciSeq++);
            if (mciSendString("open \"" + path + "\" type waveaudio alias " + alias, null, 0, IntPtr.Zero) == 0)
            {
                mciSendString("setaudio " + alias + " volume to 1000", null, 0, IntPtr.Zero);
                if (isVoice) voiceAlias = alias;
                mciSendString("play " + alias, null, 0, IntPtr.Zero);
                ThreadPool.QueueUserWorkItem(delegate(object o)
                {
                    try
                    {
                        for (int i = 0; i < 800; i++)
                        {
                            StringBuilder sb = new StringBuilder(64);
                            if (mciSendString("status " + alias + " mode", sb, 64, IntPtr.Zero) != 0) return;
                            string m = sb.ToString().Trim().ToLower();
                            if (m != "playing" && m != "paused") break;
                            Thread.Sleep(50);
                        }
                    }
                    catch { }
                    try { mciSendString("close " + alias, null, 0, IntPtr.Zero); } catch { }
                });
            }
        }

        // ===== 人声催促语音：压缩打包为嵌入资源（单文件便携，mono 16kHz PCM） =====
        static readonly string[] MaleVoices = { "Nag01", "Nag03", "Nag06", "Nag08" };
        static readonly string[] FemaleVoices = { "Nag02", "Nag04", "Nag07" };
        static int maleIdx, femaleIdx;

        /// <summary>按 NPC 性别取下一段催促语音资源名（男声 4 段、女声 3 段各自循环轮换）</summary>
        public static string VoiceFor(bool male)
        {
            return male ? MaleVoices[maleIdx++ % MaleVoices.Length]
                        : FemaleVoices[femaleIdx++ % FemaleVoices.Length];
        }

        /// <summary>从程序集嵌入资源播放语音（换段时自动中断上一段，MCI 播放；诊断/预览用）</summary>
        public static void PlayVoice(string res)
        {
            if (!Settings.SfxOn || res == null) return;
            try
            {
                string f = VoiceCacheFile(res);
                if (f != null) MciPlay(f, true);
            }
            catch { }
        }

        // ===== v2.4b：游戏内人声队列（牌面/动作/催促统一串行播放） =====
        // v2.5：语音 2× 不变调压缩（胡/自摸 4 条除外），条间间隔 60ms（原 120ms），与画面出牌周期对齐；
        // 玩家操作（StopVoice）会丢弃队列中未开播的催促语音，但牌面/动作语音属即时反馈不清除。
        public const int TileVoiceVol = 900;   // 报牌面基准音量（MCI 0~1000）
        public const int ActVoiceVol = 1000;   // 吃碰杠胡自摸 ≈ 牌面 × 1.11（比报牌面略大 10%）
        public const int VoiceGapMs = 60;      // v2.4 测试：条间间隔（原 120ms）

        class VoiceItem { public string Res; public int Vol; public bool Cancellable; }
        static readonly Queue<VoiceItem> voiceQueue = new Queue<VoiceItem>();
        static Thread voiceWorker;
        // voiceAlias 沿用下方 MCI 段的既有字段（当前正在播放的语音通道）

        /// <summary>诊断/测试：当前待播语音条数</summary>
        public static int QueueCount { get { lock (voiceQueue) return voiceQueue.Count; } }

        /// <summary>语音入队：后台线程串行播放，条间 ≥0.1 秒</summary>
        public static void QueueVoice(string res, int vol, bool cancellable)
        {
            if (!Settings.SfxOn || res == null) return;
            lock (voiceQueue)
            {
                voiceQueue.Enqueue(new VoiceItem { Res = res, Vol = vol, Cancellable = cancellable });
                if (voiceWorker == null || !voiceWorker.IsAlive)
                {
                    voiceWorker = new Thread(VoiceWorkerLoop);
                    voiceWorker.IsBackground = true;
                    voiceWorker.Start();
                }
            }
        }

        static void VoiceWorkerLoop()
        {
            while (true)
            {
                VoiceItem it;
                lock (voiceQueue)
                {
                    if (voiceQueue.Count == 0) { voiceWorker = null; return; }
                    it = voiceQueue.Dequeue();
                }
                try
                {
                    string f = VoiceCacheFile(it.Res);
                    if (f != null) MciPlayWait(f, it.Vol);   // 同步播完再取下一条
                }
                catch { }
                Thread.Sleep(VoiceGapMs);   // v2.4 测试：条间 60ms（语音已 1.95× 压缩）
            }
        }

        /// <summary>读取 WAV 播放时长（毫秒）：遍历 RIFF chunk 找真实 data 块。
        /// 豆包语音在 fmt 与 data 之间夹有 AIGC(169B)/LIST(26B) 附加块，data@248 而非标准 36；
        /// 硬编码偏移 40 会把 AIGC 块长度误当 dataSize（算出 1ms），导致播报被提前掐断。</summary>
        static int WavDurationMs(string path)
        {
            try
            {
                using (FileStream fs = File.OpenRead(path)) using (BinaryReader br = new BinaryReader(fs))
                {
                    if (fs.Length < 12) return 0;
                    fs.Position = 0;
                    if (new string(br.ReadChars(4)) != "RIFF") return 0;
                    br.ReadInt32();                                   // RIFF size
                    if (new string(br.ReadChars(4)) != "WAVE") return 0;
                    int byteRate = 0, dataSize = -1;
                    while (fs.Position + 8 <= fs.Length)
                    {
                        string id = new string(br.ReadChars(4));
                        int sz = br.ReadInt32();
                        if (sz < 0 || fs.Position + sz > fs.Length) break;
                        if (id == "fmt " && sz >= 16)
                        {
                            br.ReadInt16(); br.ReadInt16(); br.ReadInt32(); // tag / channels / sampleRate
                            byteRate = br.ReadInt32();                      // fmt @ +12
                            fs.Position += sz - 12;
                        }
                        else if (id == "data") { dataSize = sz; break; }
                        else fs.Position += sz;
                        if ((sz & 1) != 0 && fs.Position < fs.Length) fs.ReadByte(); // chunk 偶对齐
                    }
                    return (byteRate > 0 && dataSize >= 0) ? (int)((long)dataSize * 1000 / byteRate) : 0;
                }
            }
            catch { return 0; }
        }

        /// <summary>按 WAV 实际时长等待播完（不依赖设备是否支持 MCI wait），音量按条目档位（0~1000）；
        /// 轮询可被 StopVoice 及时中断；队列条间另有 120ms 空隙，保证两段语音至少空 0.1 秒</summary>
        static void MciPlayWait(string path, int vol)
        {
            string alias = "swjw" + (mciSeq++);
            if (mciSendString("open \"" + path + "\" type waveaudio alias " + alias, null, 0, IntPtr.Zero) != 0) return;
            voiceAlias = alias;
            try
            {
                mciSendString("setaudio " + alias + " volume to " + vol, null, 0, IntPtr.Zero);
                mciSendString("play " + alias, null, 0, IntPtr.Zero);
                // 优先取 MCI 设备报告的波形长度（毫秒），WAV chunk 解析为兜底；
                // 末尾再留 100ms 余量，避免尾字被切（旧版仅 +40ms 且时长误算成 1ms → 下限 200ms 掐断）。
                int need = WavDurationMs(path);
                StringBuilder sb = new StringBuilder(64);
                if (mciSendString("status " + alias + " length", sb, sb.Capacity, IntPtr.Zero) == 0)
                {
                    int mciMs;
                    if (int.TryParse(sb.ToString().Trim(), out mciMs) && mciMs > need) need = mciMs;
                }
                need = Math.Max(200, need + 100);
                int waited = 0;
                while (waited < need && voiceAlias == alias) { Thread.Sleep(50); waited += 50; }
            }
            finally
            {
                try { mciSendString("close " + alias, null, 0, IntPtr.Zero); } catch { }
                if (voiceAlias == alias) voiceAlias = "";
            }
        }

        // ===== v2.4：NPC 出牌牌名语音（豆包生成，男女各一套嵌入资源） =====
        // 牌面 0-33 → 语音素材名（素材命名：万 2 用「两万」、条 1 用「幺鸡」、筒作「桶」、字牌带「风」）
        static readonly string[] TileVoiceName = {
            "一万", "两万", "三万", "四万", "五万", "六万", "七万", "八万", "九万",
            "一桶", "二桶", "三桶", "四桶", "五桶", "六桶", "七桶", "八桶", "九桶",
            "幺鸡", "二条", "三条", "四条", "五条", "六条", "七条", "八条", "九条",
            "东风", "南风", "西风", "北风", "红中", "发财", "白板"
        };

        /// <summary>出牌报牌面（玩家或 NPC，male=发声者性别）；入语音队列串行播（音量 900）</summary>
        public static void PlayTileVoice(int tile, bool male)
        {
            if (tile < 0 || tile > 33) return;
            QueueVoice("Tile" + tile.ToString("00") + (male ? "m" : "f"), TileVoiceVol, false);
        }

        // ===== v2.4b：吃/碰/杠/胡了/自摸动作语音（素材库男女各一套），取代原合成音效与 SAPI 朗读 =====
        static readonly string[] ActVoiceKeys = { "吃", "碰", "杠", "胡了", "自摸" };
        static readonly string[] ActVoiceRes = { "ActChi", "ActPeng", "ActGang", "ActHu", "ActZimo" };

        /// <summary>吃/碰/杠/胡/自摸动作语音（male=发声者性别）；入语音队列，音量比报牌面大 10%</summary>
        public static void PlayActionVoice(string act, bool male)
        {
            int i = Array.IndexOf(ActVoiceKeys, act);
            if (i < 0) return;
            QueueVoice(ActVoiceRes[i] + (male ? "m" : "f"), ActVoiceVol, false);
        }

        /// <summary>诊断：动作名 → 素材文件名映射</summary>
        public static string ActVoiceFile(string act, bool male)
        {
            int i = Array.IndexOf(ActVoiceKeys, act);
            return i < 0 ? null : ActVoiceKeys[i] + "_" + (male ? "男" : "女") + ".wav";
        }

        /// <summary>游戏设置「试听音效」：按玩家性别依次播报 吃→碰→杠→胡了→自摸（队列自动间隔）</summary>
        public static void PlaySample(bool male)
        {
            for (int i = 0; i < ActVoiceKeys.Length; i++)
                QueueVoice(ActVoiceRes[i] + (male ? "m" : "f"), ActVoiceVol, false);
        }

        /// <summary>诊断：牌面 → 素材文件名映射</summary>
        public static string TileVoiceFile(int tile, bool male)
        {
            if (tile < 0 || tile > 33) return null;
            return TileVoiceName[tile] + "_" + (male ? "男" : "女") + ".wav";
        }

        static string VoiceCacheFile(string res)
        {
            // v2.5：缓存文件必须带上资源版本校验。旧逻辑「存在即复用」会让跨版本升级后
            // 继续播放 TEMP 里的旧语音（v2.4 未变速/1.95x 测试版），变速失效。
            // v2.5 用独立前缀，与 v2.4 / 1.95x 测试版的旧缓存彻底隔离
            string f = Path.Combine(Path.GetTempPath(), "swj25_voice_" + res + ".wav");
            using (Stream rs = Assembly.GetExecutingAssembly().GetManifestResourceStream(res))
            {
                if (rs == null) return null;
                long size = rs.Length;
                if (File.Exists(f))
                {
                    try { if (new FileInfo(f).Length == size) return f; } catch { }
                }
                using (FileStream fs = new FileStream(f, FileMode.Create, FileAccess.Write, FileShare.ReadWrite))
                {
                    byte[] buf = new byte[8192]; int n;
                    while ((n = rs.Read(buf, 0, buf.Length)) > 0) fs.Write(buf, 0, n);
                }
            }
            return f;
        }

        /// <summary>诊断：语音 WAV 实际时长（毫秒）——验证 AIGC/LIST 附加块不影响解析</summary>
        public static int VoiceDurationMs(string res)
        {
            try { string f = VoiceCacheFile(res); return f == null ? 0 : WavDurationMs(f); }
            catch { return 0; }
        }

        /// <summary>诊断：语音资源是否存在</summary>
        public static bool VoiceReady(string res)
        {
            try { using (Stream s = Assembly.GetExecutingAssembly().GetManifestResourceStream(res)) return s != null; }
            catch { return false; }
        }

        /// <summary>阶梯满分解锁庆祝 / 离场背景音乐：嵌入资源解到 TEMP 后走 MCI 非阻塞播放。</summary>
        public static void PlayMusic(bool happy)
        {
            if (!Settings.SfxOn) return;
            StopMusic();
            try
            {
                string f = MusicCacheFile(happy ? "MusicCelebrate" : "MusicMourn");
                if (f != null) MciPlay(f, false);
            }
            catch { }
        }

        /// <summary>打穿游戏通关背景音乐（约 39.4s 天涯海角旋律，循环播放直到离场/退出）。</summary>
        public static void PlayClearMusic()
        {
            if (!Settings.SfxOn) return;
            StopMusic();
            try
            {
                string f = MusicCacheFile("MusicClear");
                if (f == null) return;
                musicLoop = true;
                Thread t = new Thread(delegate()
                {
                    while (musicLoop)
                    {
                        string alias = "swjm" + (mciSeq++);
                        if (mciSendString("open \"" + f + "\" type waveaudio alias " + alias, null, 0, IntPtr.Zero) != 0) break;
                        musicAlias = alias;
                        mciSendString("setaudio " + alias + " volume to 900", null, 0, IntPtr.Zero);
                        mciSendString("play " + alias, null, 0, IntPtr.Zero);
                        for (int i = 0; i < 2000 && musicLoop; i++)
                        {
                            StringBuilder sb = new StringBuilder(64);
                            if (mciSendString("status " + alias + " mode", sb, sb.Capacity, IntPtr.Zero) != 0) break;
                            string m = sb.ToString().Trim().ToLower();
                            if (m != "playing" && m != "paused") break;
                            Thread.Sleep(50);
                        }
                        try { mciSendString("close " + alias, null, 0, IntPtr.Zero); } catch { }
                        if (musicAlias == alias) musicAlias = "";
                    }
                });
                t.IsBackground = true;
                t.Start();
            }
            catch { }
        }

        /// <summary>停止通关循环音乐（庆祝/离场单曲播完自动释放，无需调用）。</summary>
        public static void StopMusic()
        {
            musicLoop = false;
            if (musicAlias == "") return;
            try { mciSendString("close " + musicAlias, null, 0, IntPtr.Zero); } catch { }
            musicAlias = "";
        }

        static string MusicCacheFile(string res)
        {
            string f = Path.Combine(Path.GetTempPath(), "swj26_music_" + res + ".wav");
            using (Stream rs = Assembly.GetExecutingAssembly().GetManifestResourceStream(res))
            {
                if (rs == null) return null;
                long size = rs.Length;
                if (File.Exists(f))
                {
                    try { if (new FileInfo(f).Length == size) return f; } catch { }
                }
                using (FileStream fs = new FileStream(f, FileMode.Create, FileAccess.Write, FileShare.ReadWrite))
                {
                    byte[] buf = new byte[8192]; int n;
                    while ((n = rs.Read(buf, 0, buf.Length)) > 0) fs.Write(buf, 0, n);
                }
            }
            return f;
        }

        /// <summary>停止语音：中断当前播放，并丢弃队列中未开播的催促语音（牌面/动作语音保留）</summary>
        public static void StopVoice()
        {
            lock (voiceQueue)
            {
                if (voiceQueue.Count > 0)
                {
                    List<VoiceItem> keep = new List<VoiceItem>();
                    foreach (VoiceItem it in voiceQueue) if (!it.Cancellable) keep.Add(it);
                    voiceQueue.Clear();
                    foreach (VoiceItem it in keep) voiceQueue.Enqueue(it);
                }
            }
            if (voiceAlias == "") return;
            try { mciSendString("close " + voiceAlias, null, 0, IntPtr.Zero); } catch { }
            voiceAlias = "";
        }

        /// <summary>诊断用：当前语音是否真的在播放</summary>
        public static bool VoicePlaying()
        {
            if (voiceAlias == "") return false;
            try
            {
                StringBuilder sb = new StringBuilder(64);
                if (mciSendString("status " + voiceAlias + " mode", sb, 64, IntPtr.Zero) != 0) return false;
                return sb.ToString().Trim().ToLower() == "playing";
            }
            catch { return false; }
        }

        const int RATE = 22050;

        static double[] MakeWave(string name)
        {
            int len = RATE / 5;
            double[] a = new double[len];
            Random r = new Random();
            switch (name)
            {
                case "coin": return CoinWave(r);      // 天降金币：约 3 秒哗啦声
                case "ding": len = RATE / 3; a = new double[len]; Tone(a, 1568, 0.85, 0.20); Tone(a, 2093, 0.70, 0.18, 0.05); break;
                case "shuffle": len = RATE * 3 / 5; a = new double[len]; Noise(a, r, 1.00, 0.010); break;
                case "deal": len = RATE / 12; a = new double[len]; Noise(a, r, 0.95, 0.055); break;
                case "discard": Tone(a, 620, 1.00, 0.055); Noise(a, r, 0.55, 0.030); break;   // v2.4：出牌音效大幅提高音量
                case "claim": Tone(a, 760, 0.55, 0.045); Tone(a, 980, 0.42, 0.060, 0.09); break;
                case "gang": Tone(a, 180, 0.85, 0.16); Tone(a, 260, 0.50, 0.12); break;
                case "win": Arp(a); break;
                case "draw": Tone(a, 210, 0.55, 0.30); break;
                case "click": Tone(a, 880, 0.40, 0.035); break;
                case "notify": Tone(a, 660, 0.50, 0.10); Tone(a, 880, 0.45, 0.10, 0.14); break;
                default: return null;
            }
            return a;
        }

        // 天降金币：3 秒内随机撒落数十次高频金属碰撞，音量随时间衰减收尾
        static double[] CoinWave(Random r)
        {
            int len = RATE * 3;
            double[] a = new double[len];
            for (int k = 0; k < 72; k++)
            {
                double f = 1800 + r.NextDouble() * 3200;
                double at = Math.Pow(r.NextDouble(), 0.7) * 2.55;      // 前密后疏
                double amp = 0.30 + r.NextDouble() * 0.26;
                int st = (int)(at * RATE);
                int n = (int)((0.05 + r.NextDouble() * 0.06) * RATE);
                if (st + n >= len) continue;
                for (int i = 0; i < n; i++)
                {
                    double env = Math.Exp(-7.0 * i / n);
                    a[st + i] += amp * env * Math.Sin(2 * Math.PI * f * i / RATE);
                }
            }
            // 收尾：一声低频「落袋」闷响
            for (int i = 0; i < RATE / 4; i++)
            {
                double env = Math.Exp(-6.0 * i / (RATE / 4));
                a[len - 1 - i] += 0.22 * env * Math.Sin(2 * Math.PI * 160 * i / RATE);
            }
            return a;
        }

        // ===== 事件旋律：喜庆（庆祝/通关）/ 低落（被踢出局），默认约 6 秒，可指定毫秒时长 =====
        // v2.4：背景音乐取消后，本旋律改用与音效音量关联的固定响度
        public static void PlayTune(bool happy) { PlayTune(happy, 0); }
        public static void PlayTune(bool happy, int ms)
        {
            if (hMidi == IntPtr.Zero) return;
            ThreadPool.QueueUserWorkItem(delegate(object o)
            {
                try
                {
                    // 喜庆：C 大调欢快五声上行；低落：小调下行慢板
                    int[] notes = happy
                        ? new int[] { 72, 76, 79, 84, 79, 76, 72, 74, 76, 79, 76, 74, 72, 79, 84, 88, 84, 79, 76, 72, 74, 72, 76, 72 }
                        : new int[] { 64, 62, 59, 57, 55, 52, 50, 47, 50, 52, 55, 52, 50, 47, 45, 43 };
                    int step = ms > 0 ? ms / (notes.Length * 5 / 4) : (happy ? 185 : 280);   // 每音符 1.25 拍
                    int vel = Math.Max(40, Math.Min(110, Settings.SfxVol - 15));
                    try { midiOutShortMsg(hMidi, (uint)(0xC0 | ((happy ? 48 : 40) << 8))); } catch { }   // 48=管弦齐奏 40=弦乐合奏
                    for (int i = 0; i < notes.Length; i++)
                    {
                        Note(notes[i], vel, true);
                        if (i % 2 == 0) Note(notes[i] - 12, vel / 2, true);
                        Thread.Sleep(step);
                        Note(notes[i], 0, false);
                        if (i % 2 == 0) Note(notes[i] - 12, 0, false);
                        Thread.Sleep(step / 4);
                    }
                }
                catch { }
            });
        }

        static void Note(int n, int vel, bool on)
        {
            if (hMidi == IntPtr.Zero) return;
            uint msg = (uint)((on ? 0x90 : 0x80) | (n << 8) | (vel << 16));
            try { midiOutShortMsg(hMidi, msg); } catch { }
        }

        static void Tone(double[] a, double f, double amp, double dur, double offset)
        {
            int start = (int)(offset * RATE);
            int n = Math.Min((int)(dur * RATE), a.Length - start);
            if (n <= 0) return;
            for (int i = 0; i < n; i++)
            {
                double env = Math.Exp(-4.0 * i / n);
                a[start + i] += amp * env * Math.Sin(2 * Math.PI * f * i / RATE);
            }
        }
        static void Tone(double[] a, double f, double amp, double dur) { Tone(a, f, amp, dur, 0); }

        static void Noise(double[] a, Random r, double amp, double dur)
        {
            int n = Math.Min((int)(dur * RATE), a.Length);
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
                int st = k * RATE / 10;
                if (st >= a.Length) break;
                int n = Math.Min(RATE / 6, a.Length - st);
                for (int i = 0; i < n; i++)
                {
                    double env = Math.Exp(-3.5 * i / n);
                    a[st + i] += 0.50 * env * Math.Sin(2 * Math.PI * ns[k] * i / RATE);
                }
            }
        }

        static void WriteWav(Stream s, double[] a)
        {
            BinaryWriter w = new BinaryWriter(s);
            int data = a.Length * 2;
            w.Write(new char[] { 'R', 'I', 'F', 'F' });
            w.Write(36 + data);
            w.Write(new char[] { 'W', 'A', 'V', 'E' });
            w.Write(new char[] { 'f', 'm', 't', ' ' });
            w.Write(16); w.Write((short)1); w.Write((short)1);
            w.Write(RATE); w.Write(RATE * 2); w.Write((short)2); w.Write((short)16);
            w.Write(new char[] { 'd', 'a', 't', 'a' }); w.Write(data);
            foreach (double v in a)
            {
                int x = (int)(Math.Max(-1, Math.Min(1, v)) * 32000);   // v2.4：满幅输出
                w.Write((short)x);
            }
            w.Flush();
        }

    }
}
