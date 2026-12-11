using System;
using System.Collections.Generic;

namespace Mircurius.Core
{
    public enum NodeKind { Sea, Port, Event, Strait }
    public enum CargoType { Container, Oil, Bulk, RoRo, Reefer, Gas, Passengers }
    /// <summary>Gas, CarCarrier и Cruise (1.4.0) — модели с уровнями I–IV.</summary>
    public enum ShipClass { Universal, Container, Tanker, Bulker, RoRo, Gas, CarCarrier, Cruise }
    public enum VictoryMode { Capital, Record, Solo }

    /// <summary>Сценарий партии: особые условия с первого раунда.</summary>
    public enum Scenario { None, SuezCrisis, PanamaDrought, ArcticSummer, ContainerBoom }

    /// <summary>Модернизация судна (флаги, можно несколько).</summary>
    [Flags]
    public enum Upgrade
    {
        None = 0, ExtraHold = 1, FastEngine = 2, EcoEngine = 4,
        // v1.3.5
        IceClass = 8,       // ледовый класс: лёд не страшен
        Security = 16,      // охрана на борту: пираты не нападают
        StrongHull = 32,    // усиленный корпус: шторм вдвое слабее и без потери хода
        ReeferPlant = 64,   // рефустановка: рефгрузы дороже
    }

    /// <summary>
    /// Тактическая карта (v1.3). Форсаж — +2 к следующему броску; Лоцман — один переход без опасностей,
    /// канальных сборов и страховки Красного моря; Срочный фрахт — контракт с двойной оплатой и коротким сроком;
    /// Полис — следующий денежный ущерб от моря не списывается.
    /// </summary>
    public enum Tactic { Boost, Pilot, Rush, Shield }

    /// <summary>Опасность на карте (v1.3): шторм дрейфует, лёд на СМП в июле и октябре, пираты у Африки.</summary>
    public enum HazardKind { Storm, Ice, Pirates }

    public sealed class Hazard
    {
        public HazardKind Kind;
        public int Center;          // узел карты
        public int Radius = 1;      // в узлах
        public int UntilRound;      // включительно
        /// <summary>Узлы зоны (считает Game по центру и радиусу).</summary>
        public readonly HashSet<int> Nodes = new HashSet<int>();
    }

    public static class CargoInfo
    {
        public static readonly CargoType[] All =
            { CargoType.Container, CargoType.Oil, CargoType.Bulk, CargoType.RoRo, CargoType.Reefer, CargoType.Gas, CargoType.Passengers };

        public static string Name(CargoType t) => Loc.T("cargo." + t);
        public static string Short(CargoType t) => Loc.T("cargo.short." + t);

        /// <summary>
        /// Множитель ставки груза. Нефть, навалочные и ро-ро подобраны симуляцией так, чтобы при специализации
        /// все классы судов выигрывали примерно поровну (было: нефть 1,25, навалочные 1,05, ро-ро 1,20 —
        /// балкер побеждал в 9% партий, танкер в 26%).
        /// </summary>
        public static float RateMult(CargoType t) => t switch
        {
            CargoType.Container => 1.00f,
            CargoType.Oil => 1.20f,
            CargoType.Bulk => 1.20f,
            CargoType.RoRo => 1.27f,
            CargoType.Reefer => 1.35f,
            CargoType.Gas => 1.30f,
            CargoType.Passengers => 1.30f,
            _ => 1f
        };

        public static string ClassName(ShipClass c) => Loc.T("class." + c);

        public static bool CanCarry(ShipClass c, CargoType t) => c switch
        {
            // Сжиженный газ и пассажиров универсал не возит: нужны криогенные танки и каюты.
            ShipClass.Universal => t != CargoType.Gas && t != CargoType.Passengers,
            ShipClass.Container => t == CargoType.Container || t == CargoType.Reefer,
            ShipClass.Tanker => t == CargoType.Oil,
            ShipClass.Bulker => t == CargoType.Bulk,
            ShipClass.RoRo => t == CargoType.RoRo,
            ShipClass.Gas => t == CargoType.Gas,
            ShipClass.CarCarrier => t == CargoType.RoRo,
            ShipClass.Cruise => t == CargoType.Passengers,
            _ => false
        };

        /// <summary>Модель с уровнями I–IV (газовоз, автовоз, круизный лайнер).</summary>
        public static bool HasLevels(ShipClass c) => c == ShipClass.Gas || c == ShipClass.CarCarrier || c == ShipClass.Cruise;

        public const int MaxLevel = 4;
        public static readonly ShipClass[] LevelModels = { ShipClass.Gas, ShipClass.CarCarrier, ShipClass.Cruise };
    }

    public sealed class PlayerSetup
    {
        public string Name;
        public bool IsAI;
        public ShipClass StartClass = ShipClass.Universal;
        /// <summary>Уровень ИИ этой компании; −1 — общий из настроек партии (так в интерфейсе).</summary>
        public int AiLevel = -1;
    }

    public sealed class GameSettings
    {
        public List<PlayerSetup> Players = new List<PlayerSetup>();
        public VictoryMode Mode = VictoryMode.Capital;
        public int Rounds = 30;
        public bool Events = true;          // узлы-события и новости раунда
        public bool Specialization = false; // тип судна ограничивает грузы
        public bool Deadlines = true;       // сроки доставки и штрафы
        public bool Broker = true;          // без брокера бесплатно берётся только первый контракт
        public bool Fees = true;            // портовые сборы и углеродный сбор ЕС
        public bool PassPorts = false;      // можно проходить чужие порты насквозь (остановка по желанию)
        public int AiLevel = 1;             // 0 — лёгкий ИИ, 1 — обычный, 2 — сильный
        public int Seed = Environment.TickCount;
        public Scenario Scenario = Scenario.None;
        public bool Finance = true;         // кредиты и страховка
        public bool Daily;                  // «Партия дня»: общий для всех seed по дате
        /// <summary>Полная версия (разовая покупка): третье судно. Остальные платные режимы закрывает экран настройки.</summary>
        public bool FullVersion = true;
        // v1.3
        public bool Terminals = true;       // терминалы в портах: сбор с соперников и доход причала
        public bool Tactics = true;         // тактические карты
        public bool Hazards = true;         // шторма, лёд и пираты на карте
        /// <summary>v1.3.5: износ судов, поломки и ремонт в порту.</summary>
        public bool Wear = true;
        /// <summary>Задание кампании (индекс в Campaign.Missions), −1 — обычная партия.</summary>
        public int Mission = -1;
        /// <summary>1.4.0: дальность карты — 0 короткие рейсы, 1 обычные, 2 дальние (длина шага в милях).</summary>
        public int MapScale = MapGraph.NormalScale;
    }

    public sealed class Contract
    {
        public int Id;
        public CargoType Cargo;
        public int From, To;          // индексы портов
        public int Pay;               // $
        public int Distance;          // в узлах по кратчайшему пути
        public int Miles;             // в милях по кратчайшему пути (1.4.0: ставка считается от миль)
        public int DeadlineTurns;     // ходов компании на доставку
        public int TurnsElapsed;      // с момента погрузки
        /// <summary>Выгодный фрахт (v1.3): +50% к ставке, лежит на бирже до ExpiresRound — кто первым придёт, тот и возьмёт.</summary>
        public bool Hot;
        public int ExpiresRound;
        /// <summary>Срочный фрахт с тактической карты: двойная оплата, короткий срок.</summary>
        public bool Rush;

        public int TurnsLeft => DeadlineTurns - TurnsElapsed;
        public bool IsLate => TurnsElapsed > DeadlineTurns;
    }

    public sealed class Ship
    {
        public int Id;
        public int NameIndex;         // индекс имени в ship.N (−1 — запасное имя по номеру)
        public string Name => NameIndex >= 0 ? Loc.T("ship." + NameIndex) : Loc.F("ship.fallback", Id);
        public LocText NameL => NameIndex >= 0 ? new LocText("ship." + NameIndex) : new LocText("ship.fallback", Id);
        public ShipClass Class;
        public int Owner;
        public int Node;
        /// <summary>Трюмы: третий — с модернизацией ExtraHold или уровнем модели, четвёртый — только у моделей (см. HoldCount).</summary>
        public readonly Contract[] Holds = new Contract[4];
        public int SkipTurns;
        public int RollBonus;
        public bool Sunk;
        public int BoughtRound;       // 0 — стартовое судно (в стоимость компании не входит)
        public Upgrade Upgrades;
        public long UpgradeSpent;     // сколько вложено в модернизацию (в стоимость компании идёт половина)
        public bool Pilot;            // карта «Лоцман» на следующий переход
        public bool Shield;           // карта «Полис»: следующий денежный ущерб покрыт
        // v1.3.5
        public int Xp;                // доставки в срок — опыт экипажа
        public int Wear;              // износ 0…100 (модуль «Износ»)
        // 1.4.0
        /// <summary>Уровень модели I–IV (у газовоза, автовоза и лайнера; у прочих классов всегда 1).</summary>
        public int Level = 1;
        public bool Leveled => CargoInfo.HasLevels(Class);

        /// <summary>Звание экипажа: 0 — новички, 1 — опытный (≥3 доставок в срок), 2 — ветераны (≥7).</summary>
        public int CrewRank => Xp >= Rules.CrewVeteranXp ? 2 : Xp >= Rules.CrewSkilledXp ? 1 : 0;

        public bool Has(Upgrade u) => (Upgrades & u) != 0;
        /// <summary>
        /// Трюмы: обычно 2, третий — модернизация. У моделей: II уровень — третий, IV — четвёртый;
        /// автовоз берёт на трюм больше с первого уровня.
        /// </summary>
        public int HoldCount => Leveled
            ? Math.Min(4, (Level >= 4 ? 4 : Level >= 2 ? 3 : 2) + (Class == ShipClass.CarCarrier && Level < 4 ? 1 : 0))
            : Has(Upgrade.ExtraHold) ? 3 : 2;
        public int FreeHolds { get { int n = 0; for (int i = 0; i < HoldCount; i++) if (Holds[i] == null) n++; return n; } }
        public bool HasCargo { get { foreach (var h in Holds) if (h != null) return true; return false; } }
        public int CargoCount { get { int n = 0; foreach (var h in Holds) if (h != null) n++; return n; } }
        public long CargoValue { get { long v = 0; foreach (var h in Holds) if (h != null) v += h.Pay; return v; } }
    }

    public sealed class Company
    {
        public int Index;
        public string Name;
        public bool IsAI;
        public long Money;
        public int Delivered;        // доставлено в срок
        public int DeliveredLate;
        public long Revenue, Expenses;
        public long BestDelivery;     // самая дорогая доставка за партию
        public long FleetValue;       // остаточная стоимость купленных судов и модернизации (считает Game)
        public long Debt;             // кредит банка
        public bool Insured;          // страховка грузов и судов (взнос каждый раунд)
        public long InterestPaid, PremiumsPaid, InsurancePaidOut;
        public long ShipSales;        // выручено за проданные суда (не доход от перевозок)
        // Для достижений: где компания побывала и какими путями ходила.
        public readonly HashSet<int> PortsVisited = new HashSet<int>();
        public bool UsedSuez, UsedPanama, UsedNsr;
        public int AiLevel = 1;       // для компаний под управлением ИИ
        public readonly List<Ship> Ships = new List<Ship>();
        // v1.3
        public readonly List<Tactic> Hand = new List<Tactic>();   // тактические карты на руке
        public int WatchId;           // контракт, за которым следит игрок (0 — нет)
        public long TerminalValue;    // остаточная стоимость терминалов (считает Game)
        public long TerminalIncome;   // заработано терминалами за партию
        public int HotTaken;          // взято выгодных фрахтов
        public readonly int[] DeliveredCargo = new int[7];        // доставок по типам груза
        // v1.3.4: деньги за видео (бесплатная версия) — в рекорды и достижения не идут.
        public long AdBonus;
        public int AdBonusRound;      // раунд последнего бонуса (0 — не брали)
        public long NetWorth => Money + FleetValue + TerminalValue - Debt;
        /// <summary>Стоимость компании без денег за видео — для таблиц рекордов и достижений.</summary>
        public long EarnedWorth => NetWorth - AdBonus;
        /// <summary>Очки режима «Рекорд»: доставка в срок — 2, с опозданием — 1.</summary>
        public int RecordPoints => Delivered * 2 + DeliveredLate;
    }

    /// <summary>
    /// Детерминированный генератор (SplitMix64) с сохраняемым состоянием: партию можно сохранить и продолжить
    /// с тем же потоком случайностей. System.Random так не умеет.
    /// </summary>
    public sealed class GameRandom
    {
        ulong _s;
        public GameRandom(int seed) { _s = (ulong)(uint)seed * 0x9E3779B97F4A7C15UL + 0x632BE59BD9B4E019UL; }
        public ulong State { get => _s; set => _s = value; }

        ulong NextU()
        {
            ulong z = _s += 0x9E3779B97F4A7C15UL;
            z = (z ^ (z >> 30)) * 0xBF58476D1CE4E5B9UL;
            z = (z ^ (z >> 27)) * 0x94D049BB133111EBUL;
            return z ^ (z >> 31);
        }

        public int Next() => (int)(NextU() >> 33);
        public int Next(int max) => max <= 0 ? 0 : (int)((NextU() >> 33) % (ulong)max);
        public int Next(int min, int max) => min + Next(max - min);
        public double NextDouble() => (NextU() >> 11) * (1.0 / (1UL << 53));
    }

    /// <summary>Событие с выбором: игрок решает, как поступить.</summary>
    public sealed class PendingChoice
    {
        public string Id;          // ev.<Id>.title / ev.<Id>.text, варианты ev.<Id>.opt0 / opt1
        public int Options = 2;
    }

    public enum LogKind { Info, Money, Good, Bad, News }

    public readonly struct LogEntry
    {
        public readonly int Round;
        public readonly int Company;   // -1 — общая новость
        public readonly LogKind Kind;
        public readonly LocText Text;
        public LogEntry(int round, int company, LogKind kind, LocText text)
        { Round = round; Company = company; Kind = kind; Text = text; }
    }

    public static class Money
    {
        public static string Fmt(long v)
        {
            string sign = v < 0 ? "−" : "";
            long a = Math.Abs(v);
            // Китайский, японский, корейский считают десятками тысяч: «150万ドル», «65.5만 달러».
            if (a >= 10_000 && Loc.Has("money.wan")) return sign + Loc.F("money.wan", Loc.Num(a / 10_000.0, a >= 1_000_000 ? "0" : "0.#"));
            if (a >= 1_000_000) return sign + Loc.F("money.m", Loc.Num(a / 1_000_000.0, "0.00"));
            if (a >= 1_000) return sign + Loc.F("money.k", Loc.Num(a / 1000, "0"));
            return sign + Loc.F("money.u", Loc.Num(a, "0"));
        }

        /// <summary>Расстояние в морских милях: «7 330 миль».</summary>
        public static string Miles(int nm) => Loc.F("unit.nm", Loc.Num(Math.Max(0, nm), "#,0"));
    }
}
