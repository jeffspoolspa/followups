namespace Domain.Catalogs;

/// <summary>What the app does once an action is approved. Fixed in code: each one is something the app has to know how to do.</summary>
public enum Procedure
{
    /// <summary>The estimate becomes one work order. Only these actions have an estimate.</summary>
    CreateWorkOrder,

    /// <summary>A return visit: a task, with nothing to charge for.</summary>
    CreateTask,
}
