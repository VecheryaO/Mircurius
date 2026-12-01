using System;
using System.Collections.Generic;

namespace Mircurius.Core
{
    public enum NodeKind { Sea, Port, Event, Strait }
    public enum CargoType { Container, Oil, Bulk, RoRo, Reefer }
    public enum ShipClass { Universal, Container, Tanker, Bulker, RoRo }
    public enum VictoryMode { Capital, Record }

    public static class CargoInfo
    {
        public static readonly CargoType[] All =
            { CargoType.Container, CargoType.Oil, CargoType.Bulk, CargoType.RoRo, CargoType.Reefer };

        public static string Name(CargoType t) => t switch
        {
            CargoType.Container => "Контейнеры",
            CargoType.Oil => "Нефть и СПГ",
            CargoType.Bulk => "Навалочный груз",
            CargoType.RoRo => "Электромобили (ро-ро)",
            CargoType.Reefer => "Рефрижераторный груз",
            _ => t.ToString()
        };

        public static string Short(CargoType t) => t switch
        {
            CargoType.Container => "КОНТ",
            CargoType.Oil => "НЕФТЬ",
            CargoType.Bulk => "НАВАЛ",
            CargoType.RoRo => "РО-РО",
            CargoType.Reefer => "РЕФ",
            _ => "?"
        };

        public static float RateMult(CargoType t) => t switch
        {
            CargoType.Container => 1.00f,
            CargoType.Oil => 1.25f,
            CargoType.Bulk => 0.85f,
            CargoType.RoRo => 1.10f,
            CargoType.Reefer => 1.35f,
            _ => 1f
        };

        public static string ClassName(ShipClass c) => c switch
        {
            ShipClass.Universal => "Универсал",
            ShipClass.Container => "Контейнеровоз",
            ShipClass.Tanker => "Танкер",
            ShipClass.Bulker => "Балкер",
            ShipClass.RoRo => "Ро-ро",
            _ => c.ToString()
        };

        public static bool CanCarry(ShipClass c, CargoType t) => c switch
        {
            ShipClass.Universal => true,
            ShipClass.Container => t == CargoType.Container || t == CargoType.Reefer,
            ShipClass.Tanker => t == CargoType.Oil,
            ShipClass.Bulker => t == CargoType.Bulk,
            ShipClass.RoRo => t == CargoType.RoRo,
            _ => false
        };
    }

    public sealed class PlayerSetup
    {
        public string Name;
        public bool IsAI;
        public ShipClass StartClass = ShipClass.Universal;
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
        public int Seed = Environment.TickCount;
    }

    public sealed class Contract
    {
        public int Id;
        public CargoType Cargo;
        public int From, To;          // индексы портов
        public int Pay;               // $
        public int Distance;          // в узлах по кратчайшему пути
        public int DeadlineTurns;     // ходов компании на доставку
        public int TurnsElapsed;      // с момента погрузки

        public int TurnsLeft => DeadlineTurns - TurnsElapsed;
        public bool IsLate => TurnsElapsed > DeadlineTurns;
    }

    public sealed class Ship
    {
        public int Id;
        public string Name;
        public ShipClass Class;
        public int Owner;
        public int Node;
        public readonly Contract[] Holds = new Contract[2];
        public int SkipTurns;
        public int RollBonus;
        public bool Sunk;

        public int FreeHolds { get { int n = 0; foreach (var h in Holds) if (h == null) n++; return n; } }
        public bool HasCargo => Holds[0] != null || Holds[1] != null;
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
        public readonly List<Ship> Ships = new List<Ship>();
        public long NetWorth => Money + Math.Max(0, Ships.Count - 1) * (Rules.ShipPrice / 2);
    }

    public enum LogKind { Info, Money, Good, Bad, News }

    public readonly struct LogEntry
    {
        public readonly int Round;
        public readonly int Company;   // -1 — общая новость
        public readonly LogKind Kind;
        public readonly string Text;
        public LogEntry(int round, int company, LogKind kind, string text)
        { Round = round; Company = company; Kind = kind; Text = text; }
    }

    public static class Money
    {
        public static string Fmt(long v)
        {
            string sign = v < 0 ? "−" : "";
            long a = Math.Abs(v);
            if (a >= 1_000_000) return $"{sign}{a / 1_000_000.0:0.00} млн $";
            if (a >= 1_000) return $"{sign}{a / 1000} тыс $";
            return $"{sign}{a} $";
        }
    }
}
