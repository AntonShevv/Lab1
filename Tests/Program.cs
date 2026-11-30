using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using Xunit;
using Xunit.Sdk;

namespace Tests
{
    class Program
    {
        static async Task Main(string[] args)
        {
            Console.Write("Нажмите Enter для запуска тестов...");
            Console.ReadLine();

            var tests = new List<(string Name, Func<Task> Run)>();

            var testClass = new FlowerShopTests();
            tests.Add(("HTTP: получение букетов", (Func<Task>)testClass.Test1));
            tests.Add(("HTTP: два клиента одновременно", (Func<Task>)testClass.Test2));
            tests.Add(("HTTP: параллельная обработка запросов", (Func<Task>)testClass.Test3));
            tests.Add(("HTTP: повторное получение букетов", (Func<Task>)testClass.Test4));

            tests.AddRange(new PubSubTests().GetAll());

            tests.AddRange(new ClusterTests().GetAll());

            tests.AddRange(new ConfigurationTests().GetAll());

            int passed = 0;
            int failed = 0;

            foreach (var (name, run) in tests)
            {
                try
                {
                    await run();
                    Console.WriteLine($"[OK]   {name}");
                    passed++;
                }
                catch (Exception ex)
                {
                    Console.WriteLine($"[FAIL] {name}: {ex.Message}");
                    failed++;
                }
            }

            testClass.Dispose();

            Console.WriteLine();
            Console.WriteLine($"Итого: пройдено {passed}, провалено {failed} из {tests.Count}");

            Console.WriteLine("\nНажмите Enter для выхода...");
            Console.ReadLine();
        }
    }
}
