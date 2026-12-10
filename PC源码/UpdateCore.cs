using System;
using System.IO;
using System.Net;
using System.Text.RegularExpressions;

namespace GuoBiaoMahjong
{
    /// <summary>v2.7：远程更新清单（仓库根目录 version.json）。</summary>
    public class UpdateManifest
    {
        public int Code;
        public string Version = "";
        public string Note = "";
        public string PcUrl = "";
        public string AndroidUrl = "";
    }

    /// <summary>v2.7：版本检查与清单解析的共享逻辑（不含 UI；PC/安卓各自实现提示框）。</summary>
    public static class UpdateCore
    {
        static readonly string[] ManifestUrls = { AppVersion.ManifestGitee, AppVersion.ManifestGithub };

        static string RegexVal(string json, string key)
        {
            Match m = Regex.Match(json, "\"" + key + "\"\\s*:\\s*\"([^\"]*)\"");
            return m.Success ? m.Groups[1].Value : "";
        }

        static int RegexInt(string json, string key)
        {
            Match m = Regex.Match(json, "\"" + key + "\"\\s*:\\s*(\\d+)");
            return m.Success ? int.Parse(m.Groups[1].Value) : 0;
        }

        public static UpdateManifest Parse(string json)
        {
            if (string.IsNullOrEmpty(json)) return null;
            var m = new UpdateManifest();
            m.Code = RegexInt(json, "versionCode");
            m.Version = RegexVal(json, "version");
            m.Note = RegexVal(json, "note");
            m.PcUrl = RegexVal(json, "pcUrl");
            m.AndroidUrl = RegexVal(json, "androidUrl");
            return m.Code <= 0 ? null : m;
        }

        static string Fetch(string url)
        {
            try
            {
                var req = (HttpWebRequest)WebRequest.Create(url);
                req.Method = "GET";
                req.Timeout = 6000;
                req.ReadWriteTimeout = 6000;
                req.AllowAutoRedirect = true;
                req.UserAgent = "GuoBiaoMahjong/" + AppVersion.Tag;
                using (var resp = req.GetResponse())
                using (var rs = resp.GetResponseStream())
                using (var sr = new StreamReader(rs))
                    return sr.ReadToEnd();
            }
            catch { return null; }
        }

        /// <summary>
        /// 拉取远程清单并判断是否有可提示的更新。
        /// 无可更新 / 已被忽略 / 网络不可达时返回 null；否则返回清单，url 指向对应平台下载页。
        /// </summary>
        public static UpdateManifest CheckRemote(out string url)
        {
            url = null;
            UpdateManifest m = null;
            foreach (string u in ManifestUrls)
            {
                string body = Fetch(u);
                m = Parse(body);
                if (m != null) break;
            }
            if (m == null) return null;
            if (m.Code <= AppVersion.Code) return null;
            if (m.Code == Game.LoadIgnoredVersion()) return null;   // 已勾选忽略此版本
#if ANDROID
            url = string.IsNullOrEmpty(m.AndroidUrl) ? AppVersion.AndroidReleaseUrl : m.AndroidUrl;
#else
            url = string.IsNullOrEmpty(m.PcUrl) ? AppVersion.PcReleaseUrl : m.PcUrl;
#endif
            return m;
        }
    }
}
