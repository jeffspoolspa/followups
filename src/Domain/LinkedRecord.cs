namespace Domain;

/// <summary>A pointer to a record in another system. Only the ACL reads what is in it.</summary>
public sealed record LinkedRecord(string System, string Kind, string Id);
