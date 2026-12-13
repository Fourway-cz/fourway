namespace Fourway.Core.Services;

internal sealed class RaptorTrip
{
    public int Id { get; }
    public int[] Arr { get; }
    public int[] Dep { get; }

    public RaptorTrip(int id, int[] arr, int[] dep)
    {
        Id = id;
        Arr = arr;
        Dep = dep;
    }
}
