namespace Domain.Catalogs;

/// <summary>What the app does once an action is approved. Fixed in code: each one is something the app has to know how to do.</summary>
public abstract record Procedure;

/// <param name="OwnWorkOrder">False: it can share one work order with the other actions approved with it.</param>
public sealed record CreateWorkOrder(bool OwnWorkOrder) : Procedure;

public sealed record BookReturnVisit : Procedure;
