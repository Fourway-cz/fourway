namespace Fourway.Core.Services;

//Nechat jen když šéfík povolí

internal sealed class Footpath
{
    public int To { get; }
    public int Seconds { get; }

    public Footpath(int to, int seconds)
    {
        To = to;
        Seconds = seconds;
    }
}
