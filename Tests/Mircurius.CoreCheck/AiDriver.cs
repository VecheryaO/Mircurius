using System;
using System.Collections.Generic;
using System.Linq;
using Mircurius.Core;

namespace Mircurius.CoreCheck
{
    /// <summary>
    /// Ход ИИ без Unity — в том же порядке, что GameController.AiTurn:
    /// начало хода → действия в порту → бросок → выбор хода → перемещение → событие с выбором → действия в порту.
    /// Наблюдатель получает подробности хода для статистики.
    /// </summary>
    public sealed class AiDriver
    {
        public interface IObserver
        {
            /// <summary>moneyDelta — без учёта кредита; upgrades — потрачено на модернизацию.</summary>
            void PortActions(Game g, Company c, long moneyDelta, int shipsBought, long upgrades);
            void Move(Game g, Ship ship, MapGraph.Move move, StepReport rep, long moneyDelta);
            void Delivered(Game g, Ship ship, Contract c, long pay, bool late);
            void Choice(Game g, Ship ship, string id, int option, StepReport result, long moneyDelta);
            void Skipped(Game g, Ship ship);
        }

        public const int MaxStepsPerGame = 100_000;

        public static void PlayTurn(Game g, IObserver obs = null)
        {
            var ship = g.ActiveShip;
            var comp = g.Active;
            var begin = new StepReport();
            if (!g.BeginShipTurn(begin))
            {
                obs?.Skipped(g, ship);
                g.EndShipTurn();
                return;
            }

            DoPortActions(g, comp, ship, obs);

            int roll = g.RollDice();
            var moves = g.Destinations(ship, roll);
            var move = AiPlanner.ChooseMove(g, ship, moves);
            if (move != null)
            {
                // Что будет доставлено в конце пути: оплату считаем до перемещения (TurnsElapsed не меняется).
                int endPort = g.Map.Nodes[move.End].Port;
                var deliveries = new List<(Contract c, long pay, bool late)>();
                if (endPort >= 0 && !g.PortClosed(endPort))
                    foreach (var h in ship.Holds)
                        if (h != null && h.To == endPort)
                            deliveries.Add((h, g.PayOnDelivery(ship, h), g.Settings.Deadlines && h.IsLate));

                long before = comp.Money;
                var rep = g.ApplyMove(ship, move);
                obs?.Move(g, ship, move, rep, comp.Money - before);
                foreach (var d in deliveries) obs?.Delivered(g, ship, d.c, d.pay, d.late);

                if (rep.Choice != null)
                {
                    int pick = g.AiChoice(ship, rep.Choice);
                    long b2 = comp.Money;
                    var res = g.ResolveChoice(ship, rep.Choice, pick);
                    obs?.Choice(g, ship, rep.Choice.Id, pick, res, comp.Money - b2);
                }

                if (g.Map.Nodes[ship.Node].Port >= 0) DoPortActions(g, comp, ship, obs);
            }
            g.EndShipTurn();
        }

        static void DoPortActions(Game g, Company comp, Ship ship, IObserver obs)
        {
            long before = comp.Money - comp.Debt;
            int ships = comp.Ships.Count;
            long upg = comp.Ships.Sum(s => s.UpgradeSpent);
            AiPlanner.PortActions(g, ship);
            obs?.PortActions(g, comp, comp.Money - comp.Debt - before, comp.Ships.Count - ships, comp.Ships.Sum(s => s.UpgradeSpent) - upg);
        }

        /// <summary>Доиграть партию до конца. Возвращает число ходов судов.</summary>
        public static int PlayToEnd(Game g, IObserver obs = null)
        {
            int steps = 0;
            while (!g.IsOver)
            {
                if (++steps > MaxStepsPerGame) throw new InvalidOperationException("Партия не закончилась за " + MaxStepsPerGame + " ходов");
                PlayTurn(g, obs);
            }
            return steps;
        }

        /// <summary>Играть, пока не начнётся раунд round (или партия не кончится).</summary>
        public static void PlayUntilRound(Game g, int round, IObserver obs = null)
        {
            int steps = 0;
            while (!g.IsOver && g.Round < round)
            {
                if (++steps > MaxStepsPerGame) throw new InvalidOperationException("Зацикливание");
                PlayTurn(g, obs);
            }
        }

        public static GameSettings Settings(int players, int seed, Action<GameSettings> tweak = null)
        {
            var s = new GameSettings { Seed = seed };
            for (int i = 0; i < players; i++) s.Players.Add(new PlayerSetup { Name = "AI" + (i + 1), IsAI = true });
            tweak?.Invoke(s);
            return s;
        }
    }
}
