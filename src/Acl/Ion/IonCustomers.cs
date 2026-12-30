using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Application.Ports;
using Domain.FollowUps;

namespace Acl.Ion;

/// <summary>Customers, from ionservice (its docs/client-guide.md).</summary>
/// <param name="ionservice">Has its address and this app's key.</param>
public sealed class IonCustomers(HttpClient ionservice) : ICustomers
{
    public async Task<SendTo> ContactOf(Customer customer, CancellationToken cancel)
    {
        try
        {
            using var answer = await ionservice.GetAsync($"v2/customers/{Uri.EscapeDataString(customer.Id)}", cancel);
            if (answer.StatusCode == HttpStatusCode.NotFound) return new(null);
            answer.EnsureSuccessStatusCode();
            var customerThere = (await answer.Content.ReadFromJsonAsync<Row>(cancel))?.Customer;
            // ION's one field can hold several addresses. The office can change which one it goes to
            return new(customerThere?.Email?.Split([',', ';', ' '], StringSplitOptions.RemoveEmptyEntries).FirstOrDefault(),
                // Most customers have only an office phone there, so that is offered too. The office can change or clear it
                SendTo.PhoneIn(customerThere?.MobilePhone) ?? SendTo.PhoneIn(customerThere?.OfficePhone));
        }
        catch (Exception failed) when (failed is HttpRequestException or JsonException || (failed is TaskCanceledException && !cancel.IsCancellationRequested))
        {
            throw new CantLookUp("The customer's contact details", failed);
        }
    }

    private sealed record Row(Person Customer);
    private sealed record Person(string? Email, string? MobilePhone, string? OfficePhone);
}
