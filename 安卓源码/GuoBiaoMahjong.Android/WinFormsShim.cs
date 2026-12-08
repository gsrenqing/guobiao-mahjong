using System;
using System.Collections.Generic;
using System.IO;

namespace GuoBiaoMahjong.Android
{
    /// <summary>安卓存档目录（MainActivity 启动时指向 FilesDir；桌面源码 #if ANDROID 分支引用）</summary>
    public static class AndroidPaths
    {
        public static string SaveDir = "/data/data";
    }
}

namespace GuoBiaoMahjong
{
    /// <summary>
    /// 桌面版 Settings 定义在未链接的 Sound.cs 中，安卓工程需提供同名字段副本。
    /// 字段与 v2.5 完全一致：背景音乐已取消，仅保留音效/不计番/玩家性别。
    /// </summary>
    public static class Settings
    {
        public static bool SfxOn = true;
        public static int SfxVol = 100;
        public static bool NoFanHu = true;
        public static int PlayerGender = 0;   // 0=女（默认） 1=男
    }
}

namespace System.Windows.Forms
{
    /// <summary>
    /// WinForms Timer 兼容 shim：桌面版 Game.cs 的 tmrNpc/tmrDeal/tmrFocus 原样运行。
    /// 基于 Android 主线程 Handler 投递，Tick 回调始终在 UI 线程执行。
    /// </summary>
    public class Timer : IDisposable
    {
        readonly Android.OS.Handler handler = new Android.OS.Handler(Android.OS.Looper.MainLooper);
        EventHandler onTick;
        Java.Lang.IRunnable loop;
        int interval = 100;
        bool enabled;

        public int Interval
        {
            get { return interval; }
            set { interval = value; if (enabled) Restart(); }
        }

        public event EventHandler Tick
        {
            add { onTick += value; Restart(); }
            remove { onTick -= value; }
        }

        public bool Enabled { get { return enabled; } set { if (value) Start(); else Stop(); } }

        public void Start()
        {
            if (enabled) return;
            enabled = true;
            Restart();
        }

        public void Stop()
        {
            enabled = false;
            if (loop != null) handler.RemoveCallbacks(loop);
        }

        void Restart()
        {
            if (loop != null) handler.RemoveCallbacks(loop);
            loop = new Java.Lang.Runnable(delegate
            {
                if (!enabled) return;
                var h = onTick;
                if (h != null) h(this, EventArgs.Empty);
                if (loop != null && enabled) handler.PostDelayed(loop, interval);
            });
            handler.PostDelayed(loop, interval);
        }

        public void Dispose() { Stop(); }
    }

    /// <summary>GameSave.cs 非安卓分支引用的 Application 兼容壳（安卓走 #if ANDROID 分支，不实际使用）</summary>
    public static class Application
    {
        public static string LocalUserAppDataPath = "/data/data";
    }
}
