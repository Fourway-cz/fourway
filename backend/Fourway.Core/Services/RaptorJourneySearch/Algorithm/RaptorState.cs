namespace Fourway.Core.Services;

internal sealed class RaptorState
{
    public readonly int[] Best;
    public readonly RaptorLabel?[] Labels;
    public readonly bool[] IsMarked;

    // Příjezd z předchozího kola; během kola se nemění, aby se nenastoupilo dvakrát.
    public readonly int[] Tau;
    public readonly RaptorLabel?[] TauLabels;

    public readonly bool[] IsTarget;

    public readonly int[] QueuePos;

    public readonly RaptorLabel?[] TargetByRide;

    public List<int> Marked = new List<int>();

    // Marked a Spare se střídají, aby se každé kolo nealokoval nový seznam.
    public List<int> Spare = new List<int>();

    public readonly List<int> QueuedRoutes = new List<int>();

    public int TargetBest = int.MaxValue;

    public RaptorState(int stopCount, int routeCount, int maxRounds)
    {
        Best = new int[stopCount];
        Tau = new int[stopCount];
        QueuePos = new int[routeCount];
        Labels = new RaptorLabel?[stopCount];
        TauLabels = new RaptorLabel?[stopCount];
        IsMarked = new bool[stopCount];
        IsTarget = new bool[stopCount];
        TargetByRide = new RaptorLabel?[maxRounds + 2];

        for (int i = 0; i < stopCount; i++)
        {
            Best[i] = int.MaxValue;
            Tau[i] = int.MaxValue;
        }

        for (int i = 0; i < routeCount; i++)
            QueuePos[i] = int.MaxValue;
    }
}
