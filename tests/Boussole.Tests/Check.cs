namespace Boussole.Tests;

/// <summary>Mini banc d'essai, pour ne dépendre d'aucun paquet.</summary>
internal static class Check
{
    private static int _passed;
    private static int _failed;

    public static void Run(string name, Action test)
    {
        try
        {
            test();
            _passed++;
            Console.WriteLine($"  ok     {name}");
        }
        catch (Exception e)
        {
            _failed++;
            Console.WriteLine($"  ÉCHEC  {name}\n         {e.Message}");
        }
    }

    public static void True(bool condition, string what)
    {
        if (!condition) throw new InvalidOperationException(what);
    }

    public static void Equal<T>(T expected, T actual, string what)
    {
        if (!EqualityComparer<T>.Default.Equals(expected, actual))
            throw new InvalidOperationException($"{what} : attendu {expected}, obtenu {actual}");
    }

    public static int Summary()
    {
        Console.WriteLine($"{_passed} réussi(s), {_failed} échec(s)");
        return _failed == 0 ? 0 : 1;
    }
}
