namespace Domain.Catalogs;

/// <summary>A picture the office put in a details template. The text of a section says where it goes. It never changes: another picture is another photo.</summary>
public sealed record DetailsPhoto
{
    public const int Largest = 1_000_000;

    public DetailsPhoto(Guid id, byte[] jpeg)
    {
        RuleBroken.Unless(jpeg.AsSpan().StartsWith<byte>([0xFF, 0xD8, 0xFF]), "A photo has to be a JPEG.");
        RuleBroken.Unless(jpeg.Length <= Largest, "That photo is too large.");
        (Id, Jpeg) = (id, jpeg);
    }

    public Guid Id { get; }
    public byte[] Jpeg { get; }
}
