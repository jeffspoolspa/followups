using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Application.Ports;
using Domain;
using Domain.Catalogs;
using Domain.FollowUps;

namespace Acl.Ion;

/// <summary>Estimates and work orders, from ionservice (its docs/client-guide.md). In ION an estimate is a work order of the type ESTIMATE.</summary>
/// <param name="ionservice">Has its address and this app's key.</param>
/// <param name="edits">The same, with time to wait for ION to save a change.</param>
public sealed class IonWorkOrders(HttpClient ionservice, HttpClient edits, IonItems items) : IWorkOrders
{
    private const string Ion = "ION", WorkOrder = "work order", Item = "item";

    // ---- ION's own ids, from the work orders the office made in 2026 ------------------------------------------------

    private const string Estimate = "41172", GeneralService = "35197", CancelledType = "35194";
    private const string NeedsApproval = "2627", ServiceClass = "4100000000000706025";
    private const string EstimateOut = "31231", AssignmentPending = "14912";   // both Brunswick's
    private const string DueOnReceipt = "13230", Net15 = "13232";
    private const string NotInvoiced = "3", InvoicedWhenClosed = "1";

    /// <summary>More than any customer has in a year.</summary>
    private const int Most = 1000;

    public async Task<IReadOnlyList<ListedWorkOrder>> Find(Customer customer, DateOnly since, CancellationToken cancel)
    {
        var rows = await Read(customer, since, cancel);
        if (rows.Count == 0) return [];
        var listed = await items.ByCode(cancel);
        return [.. rows.Where(r => !r.NumberOnly && r.WorkOrder is { Date: not null }).Select(r => r.WorkOrder).Where(Counts).Select(w => new ListedWorkOrder(
            new(Ion, WorkOrder, w.WorkOrderNumber), w.Date!.Value, w.Type?.Id == Estimate ? WorkStage.Estimate : w.ScheduleStatus == "Closed" ? WorkStage.Done : WorkStage.Scheduled,
            Text(w.Type?.Label) is { } work ? IonItems.Sentence(work) : "Work order", Text(w.Description) ?? "", [.. (w.Lines ?? []).Select(l => Shown(l, listed))], w.TotalCharges ?? 0,
            w.Type?.Id == Estimate && w.LastSent is { } sent ? FollowUp.OfficeDay(sent) : null))];
    }

    private static bool Counts(Order w) => w.Type?.Id != CancelledType && w.ScheduleStatus != "Cancelled" && !(w.Type?.Id == Estimate && w.ScheduleStatus == "Closed");

    /// <summary>ION gives the amount of the whole line. Part of one, or an amount that doesn't divide to the cent, is kept as one line at that amount.</summary>
    private static Line Shown(OrderLine line, ILookup<string, ListedItem> listed)
    {
        var item = Text(line.Sku) is { } sku ? listed[sku].FirstOrDefault() : null;
        var name = Text(line.Description) is { } said ? IonItems.Sentence(said) : item?.Name ?? Text(line.Sku) ?? "Item";
        var (quantity, amount) = (line.Quantity ?? 1, decimal.Round(line.SalesPrice ?? 0, 2));
        var whole = quantity >= 1 && quantity == decimal.Truncate(quantity) && decimal.Round(amount / quantity, 2) * quantity == amount;
        return whole ? new(name, (int)quantity, decimal.Round(amount / quantity, 2), line.Taxable == true, item?.Link)
            : new($"{name} ({quantity:0.##})", 1, amount, line.Taxable == true, item?.Link);
    }

    private async Task<IReadOnlyList<Row>> Read(Customer customer, DateOnly since, CancellationToken cancel)
    {
        try
        {
            using var answer = await ionservice.GetAsync($"v2/customers/{Uri.EscapeDataString(customer.Id)}/work-orders?from={since:yyyy-MM-dd}&limit={Most}", cancel);
            if (answer.StatusCode == HttpStatusCode.NotFound) return [];   // ION has no such customer
            answer.EnsureSuccessStatusCode();
            return (await answer.Content.ReadFromJsonAsync<Page>(cancel))?.Items ?? [];
        }
        catch (Exception failed) when (failed is HttpRequestException or JsonException || (failed is TaskCanceledException && !cancel.IsCancellationRequested))
        {
            throw new CantLookUp("Estimates and work orders", failed);
        }
    }

    public async Task<Made> Make(Guid key, NewWorkOrder order, CancellationToken cancel)
    {
        var known = await items.ById(cancel);
        if (order.Estimate.Lines.FirstOrDefault(l => l.Listed is not { System: Ion, Kind: Item } link || !known.ContainsKey(link.Id)) is { } missing)
            return new(null, $"{missing.Item} is no longer on ION's list. Add it in ION.");

        var estimate = order.Stage == WorkStage.Estimate;
        var (id, refused) = await IonWrite.Post(ionservice, "v2/work-orders", key, "The work order", new Dictionary<string, object?>
        {
            ["customerId"] = order.Customer.Id, ["date"] = order.Date,
            ["typeId"] = estimate ? Estimate : GeneralService,
            ["assignedToId"] = estimate ? EstimateOut : AssignmentPending,
            ["termId"] = estimate ? DueOnReceipt : Net15,
            ["billingTypeId"] = estimate ? NotInvoiced : InvoicedWhenClosed,
            ["statusId"] = estimate ? NeedsApproval : null,
            ["classId"] = estimate ? ServiceClass : null,
            ["description"] = order.About,
            ["lines"] = order.Estimate.Lines.Select(l => new { itemId = l.Listed!.Id, sku = known[l.Listed.Id].Code, quantity = l.Quantity, price = l.Price }).ToList(),
        }.Where(field => field.Value is not null).ToDictionary(), cancel);
        return new(id is null ? null : new(Ion, WorkOrder, id), refused);
    }

    /// <summary>ION's preview says whether anything is left to change, so asking again after a lost answer does no harm.</summary>
    public async Task<Accepted> Accept(Guid key, LinkedRecord estimate, CancellationToken cancel)
    {
        var path = $"v2/work-orders/{Uri.EscapeDataString(estimate.Id)}/changes";
        using var looked = await edits.PostAsJsonAsync($"{path}/preview", new { typeId = GeneralService, billingTypeId = InvoicedWhenClosed }, cancel);
        if ((int)looked.StatusCode is 400 or 403 or 404 or 409 or 422) return new(null, await IonWrite.Why(looked, cancel));
        looked.EnsureSuccessStatusCode();
        var plan = (await looked.Content.ReadFromJsonAsync<Plan>(cancel))!;
        if (plan.Changes.Count == 0) return new(plan.TotalAfter, null);
        // The key holds what was seen, because ionservice takes one body for each key.
        var refused = await IonWrite.Edit(edits, path, $"{key}:{plan.Seen}", new { seen = plan.Seen, typeId = GeneralService, billingTypeId = InvoicedWhenClosed }, cancel);
        return new(refused is null ? plan.TotalAfter : null, refused);
    }

    private static string? Text(string? value) => string.IsNullOrWhiteSpace(value) ? null : value.Trim();

    // ---- ionservice's words ----------------------------------------------------------------------------------------

    private sealed record Page(IReadOnlyList<Row> Items);

    /// <param name="Seen">Names the work order as it was read, so a change made since is noticed.</param>
    private sealed record Plan(string Seen, IReadOnlyList<Change> Changes, decimal? TotalAfter);
    private sealed record Change(string Field);

    /// <param name="NumberOnly">ION no longer shows it.</param>
    private sealed record Row(Order WorkOrder, bool NumberOnly);

    /// <param name="LastSent">When ION last emailed it to the customer.</param>
    private sealed record Order(string WorkOrderNumber, DateOnly? Date, Coded? Type, string? ScheduleStatus, string? Description, decimal? TotalCharges, IReadOnlyList<OrderLine>? Lines, DateTimeOffset? LastSent);
    private sealed record Coded(string? Id, string? Label);

    /// <param name="SalesPrice">Of the whole line.</param>
    private sealed record OrderLine(string? Sku, string? Description, bool? Taxable, decimal? Quantity, decimal? SalesPrice);
}
