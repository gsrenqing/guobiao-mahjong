using System;
using System.Collections.Generic;

namespace GuoBiaoMahjong
{
    public partial class Game
    {
        // ===== 自己回合的胡/杠按钮 =====
        List<Claim> SelfTurnOffers(Player p, Claim zt)
        {
            List<Claim> l = new List<Claim>();
            if (zt != null) { zt.Caption = "胡牌"; l.Add(zt); }
            foreach (Claim g in GangOffers(p))
            {
                g.Caption = (g.GangKind == 1 ? "暗杠 " : "补杠 ") + T.Name(g.Tile);
                l.Add(g);
            }
            return l;
        }

        // ===== 收集一次弃牌的所有响应（国标优先级：胡 > 杠/碰 > 吃） =====
        List<Claim> CollectClaims(int seat, int tile)
        {
            List<Claim> l = new List<Claim>();
            HuNote = "";
            // 1) 胡（点炮）：所有家。严格国标模式下，玩家若「结构可胡但番分不足」，给出差番注解
            for (int k = 1; k <= 3; k++)
            {
                int s = (seat + k) % 4;
                Claim hu = TryHu(P[s], tile, false, false, false, false);
                if (hu != null)
                {
                    hu.Caption = "胡牌"; l.Add(hu);
                    // v2.2：玩家不受 8 番门槛，但 8 番规则开启时仍给「按国标差几番」参考
                    if (P[s].Human && !Settings.NoFanHu && hu.score != null && hu.score.Total < MIN_FAN)
                        HuNote = RulesInfo.HuNote(hu.score.Total, hu.score.Fans);
                }
                else if (P[s].Human && !Settings.NoFanHu)
                {
                    Score sc = EvalHu(P[s], tile, false, false, false, false);
                    if (sc != null && sc.Total < MIN_FAN) HuNote = RulesInfo.HuNote(sc.Total, sc.Fans);
                }
            }
            // 2) 明杠 / 碰：任意家
            for (int k = 1; k <= 3; k++)
            {
                int s = (seat + k) % 4;
                Player q = P[s];
                int n = CountIn(q.Hand, tile);
                if (n >= 3 && WallPtr <= TailPtr)
                {
                    Claim c = new Claim(); c.Type = Claim.Gang; c.Seat = s; c.Tile = tile; c.GangKind = 0;
                    c.Caption = "杠"; l.Add(c);
                }
                else if (n >= 2)
                {
                    bool want = q.Human || NpcWantsPong(q, tile);
                    if (want)
                    {
                        Claim c = new Claim(); c.Type = Claim.Pong; c.Seat = s; c.Tile = tile; c.Caption = "碰";
                        l.Add(c);
                    }
                }
            }
            // 3) 吃：仅下家
            int chiSeat = (seat + 1) % 4;
            List<Claim> chis = ChiOffers(P[chiSeat], tile);
            if (P[chiSeat].Human)
            {
                foreach (Claim c in chis) { c.Caption = "吃 " + T.Name(c.ChiUse[0]) + T.Name(c.ChiUse[1]); l.Add(c); }
            }
            else if (chis.Count > 0)
            {
                Claim best = BestChi(P[chiSeat], chis);
                if (WouldChiImprove(P[chiSeat], best)) { best.Caption = "吃"; l.Add(best); }
            }
            // 排序：类型优先级 + 座位远近
            l.Sort(delegate(Claim a, Claim b)
            {
                int pa = Rank(a.Type), pb = Rank(b.Type);
                if (pa != pb) return pa.CompareTo(pb);
                return Dist(seat, a.Seat).CompareTo(Dist(seat, b.Seat));
            });
            return l;
        }

        static int Rank(int t) { return t == Claim.Hu ? 0 : (t == Claim.Gang ? 1 : (t == Claim.Pong ? 2 : 3)); }
        static int Dist(int from, int s) { return (s + 4 - from) % 4; }

        Claim PickNpcClaim()
        {
            for (int i = 0; i < pendingClaims.Count; i++)
                if (!P[pendingClaims[i].Seat].Human)
                {
                    Claim c = pendingClaims[i];
                    pendingClaims.RemoveAt(i);
                    return c;
                }
            return null;
        }

        void ClearFocus(bool toRiver)
        {
            if (FocusSeat >= 0 && toRiver && !focusInRiver) P[FocusSeat].Discards.Add(FocusTile);
            FocusSeat = -1; FocusTile = -1;
            focusInRiver = false;
            pendingClaims.Clear();
        }

        bool NpcWantsPong(Player q, int tile)
        {
            int before = Core.Shanten(q.ConcealedCounts(), q.Melds.Count);
            int[] cc = q.ConcealedCounts(); cc[tile] -= 2;
            int after = Core.Shanten(cc, q.Melds.Count + 1);
            return after < before || (after == before && WallPtr > 95);
        }

        // ===== 执行响应 =====
        public void DoClaim(Claim c)
        {
            if (c == null) return;
            tmrFocus.Stop(); tmrNpc.Stop();
            // 中央停留牌结算：点炮胡的牌计入牌河；被吃碰杠的牌归入副露
            if (FocusSeat >= 0)
            {
                bool hu = c.Type == Claim.Hu && c.Tile >= 0;
                ClearFocus(hu);
            }
            WaitClaim = false; Offers = null;
            if (HideOffers != null) HideOffers();
            Player p = P[c.Seat];

            if (c.Type == Claim.Hu)
            {
                if (c.Tile < 0)
                {
                    FinishHand(c.Seat, -1, -1, true, c.score, false);
                    if (Voice != null) Voice(c.Seat, "自摸");   // v2.4b：自摸
                }
                else
                {
                    FinishHand(c.Seat, LastFrom, c.Tile, false, c.score, false);
                    if (Voice != null) Voice(c.Seat, "胡了");   // v2.4b：点炮胡
                }
                return;
            }
            if (c.Type == Claim.Rob)
            {
                FinishHand(c.Seat, pendingGang != null ? pendingGang.Seat : LastFrom, c.Tile, false, c.score, false);
                if (Voice != null) Voice(c.Seat, "胡了");
                return;
            }
            if (c.Type == Claim.Gang && c.GangKind != 0) { DoGang(c); return; }

            if (c.Type == Claim.Gang)
            {
                for (int i = 0; i < 3; i++) p.Hand.Remove(c.Tile);
                p.Melds.Add(Meld.Make(Meld.Gang, c.Tile, LastFrom));
                LogAdd(p.Name + " 明杠 " + T.Name(c.Tile));
                if (Voice != null) Voice(c.Seat, "杠");
            }
            else if (c.Type == Claim.Pong)
            {
                p.Hand.Remove(c.Tile); p.Hand.Remove(c.Tile);
                p.Melds.Add(Meld.Make(Meld.Pong, c.Tile, LastFrom));
                LogAdd(p.Name + " 碰 " + T.Name(c.Tile));
                if (Voice != null) Voice(c.Seat, "碰");
            }
            else if (c.Type == Claim.Chi)
            {
                foreach (int t in c.ChiUse) p.Hand.Remove(t);
                int lo = Math.Min(Math.Min(c.ChiUse[0], c.ChiUse[1]), c.Tile);
                p.Melds.Add(Meld.Make(Meld.Chi, lo, LastFrom));
                LogAdd(p.Name + " 吃 " + T.Name(c.Tile));
                if (Voice != null) Voice(c.Seat, "吃");
            }
            p.SortHand();
            DrawnSeat = -1; DrawnTile = -1;

            if (c.Type == Claim.Gang) { DrawAfterGang(c.Seat); return; }
            // 吃碰后不摸牌，直接出牌
            Turn = c.Seat;
            LastFrom = c.Seat; LastTile = -1;
            if (p.Human)
            {
                CurPhase = Phase.WaitDiscard; WaitDiscard = true;
                Status = (c.Type == Claim.Pong ? "碰" : "吃") + "后请出牌";
                Notify();
            }
            else { CurPhase = Phase.NpcWait; Notify(); Schedule(); }
        }

        // ===== 暗杠 / 补杠（含抢杠检查） =====
        public void DoGang(Claim c)
        {
            Player p = P[c.Seat];
            if (c.GangKind == 2)
            {
                // 补杠可被抢杠胡
                foreach (Player q in P)
                {
                    if (q.Seat == c.Seat) continue;
                    Score sc = TryHuCounts(q, c.Tile, true);
                    // v2.2测试版：抢杠胡——NPC 严格；玩家未勾选「不计番数」时同样严格
                    if (sc == null || (sc.Total < MIN_FAN && (!q.Human || !Settings.NoFanHu))) continue;
                    if (q.Human)
                    {
                        pendingGang = c;
                        Claim rob = new Claim(); rob.Type = Claim.Rob; rob.Seat = q.Seat; rob.Tile = c.Tile;
                        rob.score = sc; rob.Caption = "抢杠胡";
                        Offers = new List<Claim>(); Offers.Add(rob);
                        CurPhase = Phase.WaitClaim; WaitClaim = true;
                        Status = p.Name + " 补杠 " + T.Name(c.Tile) + "，可抢杠胡！";
                        if (ShowOffers != null) ShowOffers(Offers);
                        Notify(); return;
                    }
                    FinishHand(q.Seat, c.Seat, c.Tile, false, sc, false);
                    if (Voice != null) Voice(q.Seat, "胡了");
                    return;
                }
                p.Hand.Remove(c.Tile);
                foreach (Meld m in p.Melds)
                    if (m.Type == Meld.Pong && m.Tile == c.Tile)
                    { m.Type = Meld.Jiagang; m.From = -1; m.Tiles.Add(c.Tile); break; }
                LogAdd(p.Name + " 补杠 " + T.Name(c.Tile));
            }
            else
            {
                for (int i = 0; i < 4; i++) p.Hand.Remove(c.Tile);
                p.Melds.Add(Meld.Make(Meld.Angang, c.Tile, -1));
                LogAdd(p.Name + " 暗杠 " + T.Name(c.Tile));
            }
            pendingGang = null;
            if (Voice != null) Voice(c.Seat, "杠");   // v2.4b：暗杠/补杠
            p.SortHand();
            DrawAfterGang(c.Seat);
        }

        // 玩家放弃抢杠 → 补杠继续
        public void ResumePendingGang()
        {
            Claim c = pendingGang;
            pendingGang = null;
            if (c != null) DoGang(c);
        }

        /// <summary>杠后自动从岭上（牌墙末尾）摸一张补牌</summary>
        void DrawAfterGang(int seat)
        {
            Turn = seat;
            tmrFocus.Stop();
            if (WallPtr > TailPtr) { FinishHand(-1, -1, -1, false, null, false); return; }
            int t = Wall[TailPtr--];     // 国标：杠后摸岭上牌
            P[seat].Hand.Add(t);
            P[seat].SortHand();
            DrawnSeat = seat; DrawnTile = t;
            GangKai = true;
            LastIsFinal = (WallPtr > TailPtr);
            if (Sfx != null) Sfx("deal");

            Claim zt = TryHu(P[seat], -1, true, false, true, LastIsFinal);
            if (zt != null)
            {
                if (P[seat].Human)
                {
                    CurPhase = Phase.WaitDiscard; WaitDiscard = true;
                    Offers = SelfTurnOffers(P[seat], zt);
                    Status = "杠上开花！请点击「胡牌」";
                    if (ShowOffers != null) ShowOffers(Offers);
                    Notify(); return;
                }
                FinishHand(seat, -1, t, true, zt.score, false);
                if (Voice != null) Voice(seat, "自摸");   // v2.4b：杠上开花自摸
                return;
            }
            HuNote = "";
            if (P[seat].Human && !Settings.NoFanHu)
            {
                Score sc = EvalHu(P[seat], -1, true, false, true, LastIsFinal);
                if (sc != null && sc.Total < MIN_FAN) HuNote = RulesInfo.HuNote(sc.Total, sc.Fans);
            }
            if (P[seat].Human)
            {
                CurPhase = Phase.WaitDiscard; WaitDiscard = true;
                Offers = SelfTurnOffers(P[seat], null);
                Status = "杠后补牌，请出牌" + (HuNote != "" ? "；牌型胡了但差番，见右栏提示" : "");
                if (Offers.Count > 0 && ShowOffers != null) ShowOffers(Offers);
                Notify();
            }
            else { CurPhase = Phase.NpcWait; Notify(); Schedule(); }
        }

        /// <summary>v2.2 难度自适应：玩家胡 → 连胜+1；别人胡 → 连败+1；流局不计</summary>
        public void ApplyStreak(int winner)
        {
            if (winner == 0) { WinStreak++; LoseStreak = 0; }
            else if (winner > 0) { LoseStreak++; WinStreak = 0; }
            EasyMode = LoseStreak >= 3 ? true : (WinStreak >= 5 ? false : EasyMode);
            NpcGuard = EasyMode ? 6 : 15;
        }

        // ===== 国标结算：底分 8 + 番分，自摸三家付，点炮炮家付番分、其余付底分 =====
        void FinishHand(int winner, int loser, int winTile, bool selfDraw, Score sc, bool tianhu)
        {
            tmrNpc.Stop(); tmrDeal.Stop(); tmrFocus.Stop();
            HandResult res = new HandResult();
            res.Draw = winner < 0;
            res.Winner = winner; res.Loser = loser;
            res.SelfDraw = selfDraw; res.WinTile = winTile; res.score = sc;
            ApplyStreak(winner);
            if (!res.Draw)
            {
                int f = sc.Total;
                res.Fan = f;
                if (selfDraw)
                {
                    for (int i = 0; i < 4; i++) if (i != winner) res.Deltas[i] = -(BASE + f);
                    res.Deltas[winner] = 3 * (BASE + f);
                }
                else
                {
                    res.Deltas[loser] = -(BASE + f);
                    res.Deltas[winner] = BASE + f;
                    for (int i = 0; i < 4; i++)
                        if (i != winner && i != loser) { res.Deltas[i] = -BASE; res.Deltas[winner] += BASE; }
                }
                for (int i = 0; i < 4; i++) P[i].Points += res.Deltas[i];
                string how = selfDraw ? "自摸" : "点胡（" + P[loser].Name + " 放炮）";
                LogAdd("◆ " + P[winner].Name + " 胡牌！" + how + " " + f + " 番分");
                Status = P[winner].Name + " 胡牌：" + how;
                // 玩家胡牌：天降金币音效；NPC 胡牌：短促「叮」
                if (Sfx != null) Sfx(P[winner].Human ? "coin" : "ding");
            }
            else
            {
                LogAdd("—— 流局（荒庄）");
                Status = "流局";
                if (Sfx != null) Sfx("draw");
            }

            // ===== 里程碑 / 踢出局检查（100 分一档：首次满 200/300/400… 触发庆祝；-100 出局） =====
            for (int i = 0; i < 4; i++)   // v2.1：记录历史最高积分（通关排行榜用）
            {
                Player p = P[i];
                int old;
                if (!PeakScore.TryGetValue(p.Name, out old) || p.Points > old) PeakScore[p.Name] = p.Points;
            }
            SaveHighScores();   // v2.6：高分榜即时落盘到独立文件，脱离对局存档生命周期
            Banners.Clear();
            for (int i = 0; i < 4; i++)
            {
                Player p = P[i];
                while (p.Points >= 200 + Milestone[i] * 100)   // 每档只庆祝一次，同一进程内不重复
                {
                    Milestone[i]++;
                    Announce a = new Announce();
                    a.Text = p.Name + " 才高八斗威震牌桌"; a.Celebrate = true; a.Seat = i;
                    Banners.Add(a);
                }
                if (p.Points <= -100 && !Kicked[i])
                {
                    Kicked[i] = true;
                    Announce a = new Announce();
                    a.Text = p.Name + " 负债累累的离开了牌局"; a.Celebrate = false; a.Seat = i;
                    Banners.Add(a);
                    if (!p.Human)   // v2.1：NPC 被踢记录（打穿统计 + 重复出场顺序）
                    {
                        if (!KickedEver.Contains(p.Name)) KickedEver.Add(p.Name);
                        KickOrder.Add(p.Name);
                    }
                }
            }
            // v2.1：全部 NPC 均被踢过一次且玩家仍在场 → 触发打穿（结算面板后进入通关流程）
            ClearPending = GameCleared && !Kicked[0];
            LastResult = res;
            // v2.3：胡牌结算时胡家亮出全部手牌（含胡牌张）；胡牌张仍在中央大牌由结算持有，
            // 不物理并入 Hand（保持牌张总数不变量），由 UI 层在胡家手牌末尾补画展示。
            ShowWinSeat = winner >= 0 ? winner : -1;
            CurPhase = Phase.HandOver;
            WaitDiscard = false; WaitClaim = false; Offers = null;
            DrawnSeat = -1; DrawnTile = -1;
            ClearFocus(false);
            if (HideOffers != null) HideOffers();
            Notify();
            if (HandOver != null) HandOver(res);
        }

        /// <summary>结算面板「下一局」：国标庄家胡/流局连庄，闲家胡则下庄</summary>
        public void NextHand()
        {
            if (LastResult != null && !LastResult.Draw && LastResult.Winner == Dealer)
            { /* 连庄 */ }
            else
            {
                Dealer = (Dealer + 1) % 4;
                if (Dealer == 0) RoundWind = (RoundWind + 1) % 4;
            }
            HandNo++;
            NewHand();
        }
    }
}
