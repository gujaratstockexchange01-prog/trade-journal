// Tiny NUnit runner used by offline_check.py. It sits outside Assets, so Unity ignores it.
using System;
using System.Linq;
using System.Reflection;
using NUnit.Framework;

internal static class OfflineTestRunner
{
    private static int Main()
    {
        int passed = 0, failed = 0;
        foreach (Type type in Assembly.GetExecutingAssembly().GetTypes())
        foreach (MethodInfo method in type.GetMethods())
        {
            object[][] cases = method.GetCustomAttributes<TestCaseAttribute>().Select(c => c.Arguments).ToArray();
            if (cases.Length == 0 && method.GetCustomAttribute<TestAttribute>() != null) cases = new[] { new object[0] };
            foreach (object[] arguments in cases)
            {
                string name = type.Name + "." + method.Name + "(" + string.Join(", ", arguments) + ")";
                try
                {
                    object fixture = Activator.CreateInstance(type);
                    foreach (MethodInfo setUp in type.GetMethods().Where(m => m.GetCustomAttribute<SetUpAttribute>() != null))
                        setUp.Invoke(fixture, null);
                    method.Invoke(fixture, arguments);
                    Console.WriteLine("PASS test " + name);
                    passed++;
                }
                catch (Exception e)
                {
                    Console.WriteLine("FAIL test " + name + "\n" + (e.InnerException ?? e).Message);
                    failed++;
                }
            }
        }
        Console.WriteLine($"{passed} passed, {failed} failed");
        return failed == 0 && passed > 0 ? 0 : 1;
    }
}
