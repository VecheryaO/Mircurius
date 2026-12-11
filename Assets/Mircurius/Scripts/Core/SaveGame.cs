using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;

namespace Mircurius.Core
{
    /// <summary>
    /// Сохранение партии в текст: поток значений по одному в строке. Без зависимостей от Unity,
    /// поэтому проверяется в тестах ядра. Формат версионирован (первая строка).
    /// </summary>
    public sealed partial class Game
    {
        const string SaveMagic = "MIRCURIUS-SAVE";
        /// <summary>v3 (игра 1.1): 37 портов — номера узлов карты сдвинулись, сохранения v1–v2 не читаются.</summary>
        // v4 (1.2): полная версия, посещённые порты и пройденные каналы для достижений.
        // v5 (1.3): терминалы, выгодные фрахты, тактические карты, опасности, кампания.
        // v6 (1.3.4): деньги за видео у компании; карта без коротких петель (узлы v3–v5 переносятся через MapLegacy).
        // v7 (1.3.5): модуль «Износ», опыт экипажа и износ судна.
        // v8 (1.3.6): карта без узких «шпилек» у портов (узлы v6–v7 переносятся через MapLegacy.RemapV7).
        // v9 (1.3.7): Кейптаун и Джакарта на линиях, порты Лондон и Дублин (39 портов; узлы v8 — через MapLegacy.RemapV8,
        //             у старых сохранений терминалы и биржа только для первых 37 портов).
        // v10 (1.4.0): шаг карты в милях и уровень карты, два кубика, мили контракта, модели с уровнями (4 трюма),
        //             грузы «газ» и «пассажиры», новые порты (узлы v9 — через MapLegacy.RemapV9; у старых сохранений
        //             терминалы и биржа — только для портов той карты, мили контрактов считаются заново).
        const int SaveVersion = 10;
        const int MinSaveVersion = 3;
        const int SavedLogEntries = 150;

        public string Serialize()
        {
            var w = new SaveWriter();
            w.S(SaveMagic); w.I(SaveVersion);

            var s = Settings;
            w.I(s.Players.Count);
            foreach (var p in s.Players) { w.S(p.Name); w.B(p.IsAI); w.I((int)p.StartClass); w.I(p.AiLevel); }
            w.I((int)s.Mode); w.I(s.Rounds); w.B(s.Events); w.B(s.Specialization); w.B(s.Deadlines); w.B(s.Broker); w.B(s.Fees); w.I(s.Seed); w.B(s.PassPorts); w.I(s.AiLevel);
            w.I((int)s.Scenario); w.B(s.Finance); w.B(s.Daily); w.B(s.FullVersion);
            w.B(s.Terminals); w.B(s.Tactics); w.B(s.Hazards); w.I(s.Mission);
            w.B(s.Wear);
            w.I(s.MapScale);

            w.U(Rng.State);
            w.I(Round); w.I(CurrentCompany); w.I(CurrentShip); w.B(IsOver); w.I(LastRoll); w.I(SoloRound);
            w.I(_nextContractId); w.I(_nextShipId);
            w.I(MissionRound);
            foreach (int o in TerminalOwner) w.I(o);
            w.I(Hazards.Count);
            foreach (var h in Hazards) { w.I((int)h.Kind); w.I(h.Center); w.I(h.Radius); w.I(h.UntilRound); }

            foreach (var c in Companies)
            {
                w.L(c.Money); w.I(c.Delivered); w.I(c.DeliveredLate); w.L(c.Revenue); w.L(c.Expenses); w.L(c.BestDelivery);
                w.L(c.Debt); w.B(c.Insured); w.L(c.InterestPaid); w.L(c.PremiumsPaid); w.L(c.InsurancePaidOut); w.L(c.ShipSales); w.I(c.AiLevel);
                w.B(c.UsedSuez); w.B(c.UsedPanama); w.B(c.UsedNsr); w.I(c.PortsVisited.Count); foreach (var p in c.PortsVisited) w.I(p);
                w.I(c.Hand.Count); foreach (var t in c.Hand) w.I((int)t);
                w.I(c.WatchId); w.L(c.TerminalIncome); w.I(c.HotTaken);
                foreach (int n in c.DeliveredCargo) w.I(n);
                w.L(c.AdBonus); w.I(c.AdBonusRound);
                w.I(c.Ships.Count);
                foreach (var sh in c.Ships)
                {
                    w.I(sh.Id); w.I(sh.NameIndex); w.I((int)sh.Class); w.I(sh.Node); w.I(sh.SkipTurns); w.I(sh.RollBonus);
                    w.B(sh.Sunk); w.I(sh.BoughtRound); w.I((int)sh.Upgrades); w.L(sh.UpgradeSpent);
                    w.B(sh.Pilot); w.B(sh.Shield);
                    w.I(sh.Xp); w.I(sh.Wear);
                    w.I(sh.Level);
                    foreach (var h in sh.Holds) { w.B(h != null); if (h != null) WriteContract(w, h); }
                }
            }

            foreach (var list in Market) { w.I(list.Count); foreach (var c in list) WriteContract(w, c); }

            w.I(Effects.Count);
            foreach (var e in Effects) { w.I((int)e.Type); w.I(e.UntilRound); w.I((int)e.Cargo); w.I(e.Port); WriteText(w, e.Title); }

            int from = Math.Max(0, Log.Count - SavedLogEntries);
            w.I(Log.Count - from);
            for (int i = from; i < Log.Count; i++)
            {
                var e = Log[i];
                w.I(e.Round); w.I(e.Company); w.I((int)e.Kind); WriteText(w, e.Text);
            }
            return w.ToString();
        }

        /// <summary>Восстановить партию. null — сохранение повреждено или от другой версии.</summary>
        public static Game Deserialize(string text)
        {
            try
            {
                var r = new SaveReader(text);
                if (r.S() != SaveMagic) return null;
                int version = r.I();
                if (version < MinSaveVersion || version > SaveVersion) return null;

                var s = new GameSettings();
                int players = r.I();
                for (int i = 0; i < players; i++) s.Players.Add(new PlayerSetup { Name = r.S(), IsAI = r.B(), StartClass = (ShipClass)r.I(), AiLevel = r.I() });
                s.Mode = (VictoryMode)r.I(); s.Rounds = r.I(); s.Events = r.B(); s.Specialization = r.B(); s.Deadlines = r.B();
                s.Broker = r.B(); s.Fees = r.B(); s.Seed = r.I();
                s.PassPorts = r.B(); s.AiLevel = r.I();
                s.Scenario = (Scenario)r.I(); s.Finance = r.B(); s.Daily = r.B();
                if (version >= 4) s.FullVersion = r.B();
                // Партии 1.2 продолжаются по старым правилам: без терминалов, карт и опасностей.
                if (version >= 5) { s.Terminals = r.B(); s.Tactics = r.B(); s.Hazards = r.B(); s.Mission = r.I(); }
                else { s.Terminals = false; s.Tactics = false; s.Hazards = false; s.Mission = -1; }
                // Партии до 1.3.5 продолжаются без износа.
                s.Wear = version >= 7 && r.B();
                s.MapScale = version >= 10 ? r.I() : MapGraph.NormalScale;
                if (s.MapScale < 0 || s.MapScale >= MapGraph.StepNmByScale.Length) return null;

                var g = new Game(s, false);
                g.Rng.State = r.U();
                g.Round = r.I(); g.CurrentCompany = r.I(); g.CurrentShip = r.I(); g.IsOver = r.B(); g.LastRoll = r.I(); g.SoloRound = r.I();
                g._nextContractId = r.I(); g._nextShipId = r.I();
                int savedPorts = version >= 10 ? WorldData.Ports.Length : version >= 9 ? MapLegacy.PortsV9 : MapLegacy.OldPorts;
                int savedCargo = version >= 10 ? 7 : 5, savedHolds = version >= 10 ? 4 : 3;
                if (version >= 5)
                {
                    g.MissionRound = r.I();
                    for (int p = 0; p < g.TerminalOwner.Length; p++) g.TerminalOwner[p] = -1;
                    for (int p = 0; p < savedPorts; p++) { g.TerminalOwner[p] = r.I(); if (g.TerminalOwner[p] < -1 || g.TerminalOwner[p] >= players) return null; }
                    int hz = r.I();
                    for (int k = 0; k < hz; k++)
                    {
                        var h = new Hazard { Kind = (HazardKind)r.I(), Center = r.I(), Radius = r.I(), UntilRound = r.I() };
                        if (version < 6) h.Center = MapLegacy.RemapV5(g.Map, h.Center);        // карта до 1.3.4
                        else if (version < 8) h.Center = MapLegacy.RemapV7(g.Map, h.Center);   // карта 1.3.4–1.3.5
                        else if (version < 9) h.Center = MapLegacy.RemapV8(g.Map, h.Center);   // карта 1.3.6
                        else if (version < 10) h.Center = MapLegacy.RemapV9(g.Map, h.Center);  // карта 1.3.7
                        if (h.Center < 0 || h.Center >= g.Map.Nodes.Count) return null;
                        g.RebuildHazard(h);
                        g.Hazards.Add(h);
                    }
                }

                for (int i = 0; i < players; i++)
                {
                    var c = new Company { Index = i, Name = s.Players[i].Name, IsAI = s.Players[i].IsAI };
                    c.Money = r.L(); c.Delivered = r.I(); c.DeliveredLate = r.I(); c.Revenue = r.L(); c.Expenses = r.L(); c.BestDelivery = r.L();
                    c.Debt = r.L(); c.Insured = r.B(); c.InterestPaid = r.L(); c.PremiumsPaid = r.L(); c.InsurancePaidOut = r.L(); c.ShipSales = r.L(); c.AiLevel = r.I();
                    if (version >= 4) { c.UsedSuez = r.B(); c.UsedPanama = r.B(); c.UsedNsr = r.B(); int pv = r.I(); for (int k = 0; k < pv; k++) c.PortsVisited.Add(r.I()); }
                    if (version >= 5)
                    {
                        int hand = r.I();
                        for (int k = 0; k < hand; k++) c.Hand.Add((Tactic)r.I());
                        c.WatchId = r.I(); c.TerminalIncome = r.L(); c.HotTaken = r.I();
                        for (int k = 0; k < savedCargo; k++) c.DeliveredCargo[k] = r.I();
                    }
                    if (version >= 6) { c.AdBonus = r.L(); c.AdBonusRound = r.I(); }
                    int ships = r.I();
                    for (int k = 0; k < ships; k++)
                    {
                        var sh = new Ship
                        {
                            Id = r.I(), NameIndex = r.I(), Class = (ShipClass)r.I(), Node = r.I(), SkipTurns = r.I(), RollBonus = r.I(),
                            Sunk = r.B(), BoughtRound = r.I(), Upgrades = (Upgrade)r.I(), UpgradeSpent = r.L(), Owner = i
                        };
                        if (version >= 5) { sh.Pilot = r.B(); sh.Shield = r.B(); }
                        if (version >= 7) { sh.Xp = r.I(); sh.Wear = r.I(); }
                        if (version >= 10) sh.Level = r.I();
                        if (sh.Level < 1 || sh.Level > CargoInfo.MaxLevel) return null;
                        // Карта до 1.3.4: промежуточные узлы пронумерованы иначе — судно ставим в ближайшую точку новой карты.
                        if (version < 6) sh.Node = MapLegacy.RemapV5(g.Map, sh.Node);
                        else if (version < 8) sh.Node = MapLegacy.RemapV7(g.Map, sh.Node);   // карта 1.3.4–1.3.5
                        else if (version < 9) sh.Node = MapLegacy.RemapV8(g.Map, sh.Node);   // карта 1.3.6
                        else if (version < 10) sh.Node = MapLegacy.RemapV9(g.Map, sh.Node);  // карта 1.3.7
                        for (int h = 0; h < savedHolds; h++) sh.Holds[h] = r.B() ? ReadContract(r, version) : null;
                        c.Ships.Add(sh);
                    }
                    g.Companies.Add(c);
                }

                for (int p = 0; p < savedPorts; p++) { int n = r.I(); for (int k = 0; k < n; k++) g.Market[p].Add(ReadContract(r, version)); }
                foreach (var list in g.Market) foreach (var ct in list) if (ct.From < 0 || ct.To < 0 || ct.To >= WorldData.Ports.Length) return null;
                // Контракты старых карт: дальность в узлах и милях — по новой карте (оплата и срок остаются).
                if (version < 10)
                {
                    foreach (var list in g.Market) foreach (var ct in list) g.FixLegacyContract(ct);
                    foreach (var c in g.Companies) foreach (var sh in c.Ships) foreach (var ct in sh.Holds) if (ct != null) g.FixLegacyContract(ct);
                }

                int fx = r.I();
                for (int k = 0; k < fx; k++)
                    g.Effects.Add(new ActiveEffect { Type = (GlobalEffect)r.I(), UntilRound = r.I(), Cargo = (CargoType)r.I(), Port = r.I(), Title = ReadText(r) });

                int logs = r.I();
                for (int k = 0; k < logs; k++)
                {
                    int round = r.I(), comp = r.I(); var kind = (LogKind)r.I();
                    g.Log.Add(new LogEntry(round, comp, kind, ReadText(r)));
                }

                // Проверка целостности: индексы в пределах карты и списков.
                if (g.CurrentCompany < 0 || g.CurrentCompany >= g.Companies.Count) return null;
                if (g.CurrentShip < 0 || g.CurrentShip >= g.Active.Ships.Count) return null;
                foreach (var c in g.Companies) foreach (var sh in c.Ships) if (sh.Node < 0 || sh.Node >= g.Map.Nodes.Count) return null;
                g.UpdateFleetValues();
                return g;
            }
            catch (Exception) { return null; }
        }

        static void WriteContract(SaveWriter w, Contract c)
        {
            w.I(c.Id); w.I((int)c.Cargo); w.I(c.From); w.I(c.To); w.I(c.Pay); w.I(c.Distance); w.I(c.DeadlineTurns); w.I(c.TurnsElapsed);
            w.B(c.Hot); w.I(c.ExpiresRound); w.B(c.Rush);
            w.I(c.Miles);
        }

        static Contract ReadContract(SaveReader r, int version)
        {
            var c = new Contract
            {
                Id = r.I(), Cargo = (CargoType)r.I(), From = r.I(), To = r.I(), Pay = r.I(), Distance = r.I(), DeadlineTurns = r.I(), TurnsElapsed = r.I()
            };
            if (version >= 5) { c.Hot = r.B(); c.ExpiresRound = r.I(); c.Rush = r.B(); }
            if (version >= 10) c.Miles = r.I();
            return c;
        }

        // LocText: n — null, r — готовая строка, c — склейка частей, k — ключ с аргументами.
        static void WriteText(SaveWriter w, LocText t)
        {
            if (t == null) { w.S("n"); return; }
            if (t.Parts != null) { w.S("c"); w.I(t.Parts.Length); foreach (var p in t.Parts) WriteText(w, p); return; }
            if (t.RawText != null) { w.S("r"); w.S(t.RawText); return; }
            w.S("k"); w.S(t.Key);
            var args = t.Args ?? Array.Empty<object>();
            w.I(args.Length);
            foreach (var a in args)
            {
                switch (a)
                {
                    case LocText lt: w.S("t"); WriteText(w, lt); break;
                    case Cash cash: w.S("$"); w.L(cash.Value); break;
                    case DateArg d: w.S("d"); w.L(d.Value.Ticks); break;
                    case int i: w.S("i"); w.I(i); break;
                    case long l: w.S("l"); w.L(l); break;
                    default: w.S("s"); w.S(Convert.ToString(a, CultureInfo.InvariantCulture)); break;
                }
            }
        }

        static LocText ReadText(SaveReader r)
        {
            switch (r.S())
            {
                case "n": return null;
                case "r": return LocText.Raw(r.S());
                case "c":
                    {
                        int n = r.I();
                        var parts = new LocText[n];
                        for (int i = 0; i < n; i++) parts[i] = ReadText(r);
                        return LocText.Concat(parts);
                    }
                default:
                    {
                        string key = r.S();
                        int n = r.I();
                        var args = new object[n];
                        for (int i = 0; i < n; i++)
                        {
                            switch (r.S())
                            {
                                case "t": args[i] = ReadText(r); break;
                                case "$": args[i] = new Cash(r.L()); break;
                                case "d": args[i] = new DateArg(new DateTime(r.L())); break;
                                case "i": args[i] = r.I(); break;
                                case "l": args[i] = r.L(); break;
                                default: args[i] = r.S(); break;
                            }
                        }
                        return new LocText(key, args);
                    }
            }
        }

        sealed class SaveWriter
        {
            readonly StringBuilder _sb = new StringBuilder();
            void Put(string v) => _sb.Append(v).Append('\n');
            public void S(string v) => Put((v ?? "").Replace("\\", "\\\\").Replace("\n", "\\n").Replace("\r", ""));
            public void I(int v) => Put(v.ToString(CultureInfo.InvariantCulture));
            public void L(long v) => Put(v.ToString(CultureInfo.InvariantCulture));
            public void U(ulong v) => Put(v.ToString(CultureInfo.InvariantCulture));
            public void B(bool v) => Put(v ? "1" : "0");
            public override string ToString() => _sb.ToString();
        }

        sealed class SaveReader
        {
            readonly string[] _lines;
            int _i;
            public SaveReader(string text) { _lines = text.Replace("\r", "").Split('\n'); }
            string Next() => _lines[_i++];
            public string S()
            {
                var v = Next();
                if (v.IndexOf('\\') < 0) return v;
                var sb = new StringBuilder(v.Length);
                for (int k = 0; k < v.Length; k++)
                {
                    if (v[k] == '\\' && k + 1 < v.Length) { sb.Append(v[k + 1] == 'n' ? '\n' : v[k + 1]); k++; }
                    else sb.Append(v[k]);
                }
                return sb.ToString();
            }
            public int I() => int.Parse(Next(), CultureInfo.InvariantCulture);
            public long L() => long.Parse(Next(), CultureInfo.InvariantCulture);
            public ulong U() => ulong.Parse(Next(), CultureInfo.InvariantCulture);
            public bool B() => Next() == "1";
        }
    }
}
