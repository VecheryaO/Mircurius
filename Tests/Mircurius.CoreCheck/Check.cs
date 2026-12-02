using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Reflection;

namespace Mircurius.CoreCheck
{
    /// <summary>Метод-тест: public static void, без параметров.</summary>
    [AttributeUsage(AttributeTargets.Method)]
    public sealed class TestAttribute : Attribute { }

    public sealed class CheckFailed : Exception
    {
        public CheckFailed(string msg) : base(msg) { }
    }

    /// <summary>Минимальный набор проверок — без NuGet-зависимостей.</summary>
    public static class Check
    {
        public static void True(bool cond, string what)
        {
            if (!cond) throw new CheckFailed(what);
        }

        public static void Equal<T>(T expected, T actual, string what)
        {
            if (!EqualityComparer<T>.Default.Equals(expected, actual))
                throw new CheckFailed($"{what}: ожидалось {expected}, получено {actual}");
        }

        /// <summary>Запустить все тесты из сборки. filter — подстрока имени.</summary>
        public static int RunAll(string filter)
        {
            var tests = typeof(Check).Assembly.GetTypes()
                .SelectMany(t => t.GetMethods(BindingFlags.Public | BindingFlags.Static))
                .Where(m => m.GetCustomAttribute<TestAttribute>() != null)
                .Where(m => string.IsNullOrEmpty(filter) || (m.DeclaringType.Name + "." + m.Name).IndexOf(filter, StringComparison.OrdinalIgnoreCase) >= 0)
                .OrderBy(m => m.DeclaringType.Name).ThenBy(m => m.MetadataToken)
                .ToList();

            int failed = 0;
            var total = Stopwatch.StartNew();
            foreach (var m in tests)
            {
                string name = m.DeclaringType.Name + "." + m.Name;
                var sw = Stopwatch.StartNew();
                try
                {
                    m.Invoke(null, null);
                    Console.WriteLine($"  ok    {name}  ({sw.ElapsedMilliseconds} мс)");
                }
                catch (TargetInvocationException ex)
                {
                    failed++;
                    var inner = ex.InnerException;
                    Console.ForegroundColor = ConsoleColor.Red;
                    Console.WriteLine($"  FAIL  {name}");
                    Console.ResetColor();
                    Console.WriteLine("        " + (inner is CheckFailed ? inner.Message : inner.ToString()).Replace("\n", "\n        "));
                }
            }
            Console.WriteLine();
            Console.WriteLine($"Тестов: {tests.Count}, провалено: {failed}, время: {total.Elapsed.TotalSeconds:0.0} с");
            return failed == 0 ? 0 : 1;
        }
    }
}
