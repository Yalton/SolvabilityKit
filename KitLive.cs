namespace SolvabilityKit;

/// <summary>Prints the liveness marker once per process, from whichever kit type is used first.</summary>
internal static class KitLive
{
    private static int _announced;

    // Plain stdout, not GD.Print: the kit has no Godot dependency.
    public static void Announce()
    {
        if (System.Threading.Interlocked.Exchange(ref _announced, 1) == 0)
            System.Console.WriteLine("[SolvabilityKit] live");
    }
}
