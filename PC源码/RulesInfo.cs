using System;
using System.Collections.Generic;
using System.Text;

namespace GuoBiaoMahjong
{
    /// <summary>
    /// 国标麻将规则知识模块（蒸馏自 8 番起胡 / 番种计分 / 凑番实战资料）。
    /// 供程序内「番数不足」注解与规则速查使用：胡牌结构必须完整，且番种分累计 ≥ 8。
    /// </summary>
    public static class RulesInfo
    {
        public const int MinFan = 8;
        public const int BaseScore = 8;

        // 胡牌结构（玩家对「可胡」最常见的误解：凑成一组面子 ≠ 胡牌）
        public static readonly string StructureRule =
            "胡牌需把 14 张牌完整拆成 4 组面子（顺子/刻子/杠）+ 1 对将牌；" +
            "或七对、十三幺等特殊牌型。仅「凑成一个对子 / 刻子 / 顺子」只是组成一组，尚不构成胡牌。";

        public static readonly string FanRule =
            "国标（MCR）规定 8 番起胡：番种分累计必须 ≥ 8 才允许胡牌，番种之间按「就高不就低、不可重复」原则计。" +
            "特别注意：一个番种都数不出时按「无番胡」计 8 分；但只数出 1~7 分零碎番种时，反而达不到 8 番门槛。";

        // 常见凑够 8 番的高性价比路径
        public static readonly string[] FanPaths = {
            "混一色 6 + 碰碰胡 6 = 12 番（最常见）",
            "清一色 24 / 七对 24 / 十三幺 88（成型即够）",
            "杠上开花 8、抢杠胡 8、海底捞月 8（单番即达标）",
            "门前清 2 + 平胡 2 + 自摸 1 + 缺一门 1 + 无字 1 + 幺九刻 1 = 8 番",
            "全求人 6 + 自摸 1 + 缺一门 1 = 8 番",
            "三色三同顺 8 / 三色三节高 8 / 花龙 8（组合番一步到位）"
        };

        public static readonly string ScoreRule =
            "计分：底分 8 + 番种分。自摸时三家各付 (8+番分)；点炮时放炮家付 (8+番分)，另两家各付底分 8。";

        /// <summary>生成「结构已胡但番分不足」的注解文本（严格国标模式）</summary>
        public static string HuNote(int fan, List<string> fans)
        {
            StringBuilder sb = new StringBuilder();
            int lack = Math.Max(1, MinFan - fan);
            sb.Append("距离胡牌番数要求还差 ").Append(lack).Append(" 番：当前 ");
            sb.Append(fan).Append(" 番，国标需 ≥ ").Append(MinFan).Append(" 番。");
            if (fans != null && fans.Count > 0)
                sb.Append("已数出：").Append(string.Join("、", fans.ToArray())).Append("。");
            sb.Append(" 凑番提示：").Append(PickPath(fan));
            return sb.ToString();
        }

        static string PickPath(int fan)
        {
            int need = MinFan - fan;
            if (need <= 1) return "只差 1 番，可争取自摸(1)或幺九刻(1)。";
            if (need <= 2) return "差 2 番，可争取门前清(2)或平胡(2)。";
            if (need <= 4) return FanPaths[3];
            return FanPaths[0];
        }

        /// <summary>规则速查（声音选项窗口「规则速查」按钮）</summary>
        public static string Brief()
        {
            StringBuilder sb = new StringBuilder();
            sb.AppendLine("【三亚国标麻将 · 规则速查】");
            sb.AppendLine();
            sb.AppendLine("一、胡牌结构");
            sb.AppendLine(StructureRule);
            sb.AppendLine();
            sb.AppendLine("二、" + FanRule);
            sb.AppendLine();
            sb.AppendLine("三、" + ScoreRule);
            sb.AppendLine();
            sb.AppendLine("四、常见凑番路径");
            foreach (string s in FanPaths) sb.AppendLine("· " + s);
            sb.AppendLine();
            sb.AppendLine("五、基本技巧");
            sb.AppendLine("· 先定番种路线再舍牌：优先保留能凑成混一色/碰碰胡/清一色的同色或刻子。");
            sb.AppendLine("· 门清自摸是最稳定的基础分来源（门前清 2 + 自摸 1），非必要不轻易吃碰。");
            sb.AppendLine("· 差番时不要强行胡：继续换牌凑够 8 番，或改做大番牌型。");
            sb.AppendLine("· 记住「无番胡 8 分」：一个番都数不出反而能胡，只有 1~7 分才不能胡。");
            return sb.ToString();
        }
    }
}
