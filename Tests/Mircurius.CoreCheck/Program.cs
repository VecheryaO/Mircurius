using System;
using System.Text;

namespace Mircurius.CoreCheck
{
    public static class Program
    {
        public static int Main(string[] args)
        {
            Console.OutputEncoding = Encoding.UTF8;
            string cmd = args.Length > 0 ? args[0] : "test";
            switch (cmd)
            {
                case "test":
                    return Check.RunAll(args.Length > 1 ? args[1] : null);
                case "sim":
                    {
                        int games = args.Length > 1 ? int.Parse(args[1]) : 300;
                        string filter = args.Length > 2 && args[2] != "-" ? args[2] : null;
                        string outFile = args.Length > 3 ? args[3] : null;
                        return Simulator.Run(games, filter, outFile);
                    }
                case "missions":
                    return Simulator.Missions(args.Length > 1 ? int.Parse(args[1]) : 200);
                case "loops":
                    {
                        // Петли карты не длиннее N шагов (по умолчанию 12) — для ручной проверки маршрутов.
                        var loops = MapTests.ShortLoops(args.Length > 1 ? int.Parse(args[1]) : 12);
                        foreach (var l in loops) Console.WriteLine(l);
                        Console.WriteLine("Петель: " + loops.Count);
                        return 0;
                    }
                case "mapdump":
                    MapAudit.Dump(args[1]);
                    return 0;
                case "mapaudit":
                    MapAudit.Print(args.Length > 1 ? float.Parse(args[1], System.Globalization.CultureInfo.InvariantCulture) : 60f,
                                   args.Length > 2 ? float.Parse(args[2], System.Globalization.CultureInfo.InvariantCulture) : 35f);
                    return 0;
                case "calib":
                    MapAudit.Calibrate();
                    return 0;
                case "pace":
                    MapAudit.Pace(args.Length > 1 ? int.Parse(args[1]) : 100);
                    return 0;
                case "value":
                    return Simulator.ValueExperiment(args.Length > 1 ? int.Parse(args[1]) : 4000);
                default:
                    Console.WriteLine("Команды:\n  test [фильтр]                         — тесты ядра\n  sim [партий] [фильтр|-] [файл.md]     — симуляция баланса");
                    return 2;
            }
        }
    }
}
