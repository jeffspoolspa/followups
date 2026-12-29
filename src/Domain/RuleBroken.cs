namespace Domain;

/// <summary>Something the model does not allow. The message is written for the person who tried it.</summary>
public sealed class RuleBroken(string message) : Exception(message)
{
    internal static void Unless(bool allowed, string message)
    {
        if (!allowed) throw new RuleBroken(message);
    }
}
