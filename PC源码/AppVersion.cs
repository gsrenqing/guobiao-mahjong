namespace GuoBiaoMahjong
{
    /// <summary>v2.7：版本号与远程更新清单地址（PC/安卓双端共用）。</summary>
    public static class AppVersion
    {
        // 数值版本号：每发布一版递增；更新比对以该数值为准（2.7.0 → 270）
        public const int Code = 270;
        public const string Name = "2.7.0";
        public const string Tag = "v2.7";

        // 远程清单（JSON）：优先 Gitee 主仓，失败再回退 GitHub 备份
        public const string ManifestGitee = "https://gitee.com/oldnewbie/guobiao-mahjong/raw/main/version.json";
        public const string ManifestGithub = "https://raw.githubusercontent.com/gsrenqing/guobiao-mahjong/main/version.json";

        // 下载页（更新提示框「确定」后打开）
        public const string PcReleaseUrl = "https://gitee.com/oldnewbie/guobiao-mahjong/releases";
        public const string AndroidReleaseUrl = "https://gitee.com/oldnewbie/guobiao-mahjong/releases";
    }
}
